using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Domain.Entities;
using ATOGRegistration.Infrastructure.Data;
using ATOGRegistration.Shared.Models;
using ATOGRegistration.Workflow.Interfaces;
using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace ATOGRegistration.Infrastructure.Services.Master
{
    /// <summary>
    /// Document requirements of application types, turned into the form's own questions so the form shows and requires
    /// them as answers change (no service-specific code): one file question doc_&lt;code&gt; per document with visibleIf /
    /// requiredIf from the rules, and the chosen master items' yes/no extra fields as calculated values
    /// (&lt;question&gt;_&lt;field&gt;, e.g. {purposes_asksHotel}) that other questions' conditions can use.
    /// </summary>
    public class FormDocumentChecklist : IFormDocumentChecklist
    {
        public const string PanelProperty = "documentChecklist";
        private const string DefaultItemsAttribute = "documents";
        private static readonly Regex CodePattern = new("^[a-z0-9_]{1,50}$", RegexOptions.Compiled);
        private static readonly Regex NamePattern = new("^[A-Za-z][A-Za-z0-9_.-]{0,99}$", RegexOptions.Compiled);

        private readonly ApplicationDbContext _db;
        private readonly IWorkflowServiceCatalog _services;
        private readonly ILogger<FormDocumentChecklist> _logger;

        public FormDocumentChecklist(ApplicationDbContext db, IWorkflowServiceCatalog services, ILogger<FormDocumentChecklist> logger)
        {
            _db = db;
            _services = services;
            _logger = logger;
        }

        // ------------------------------------------------------------------ rules

        public async Task<IReadOnlyList<FormDocumentRuleDto>> ListRulesAsync(string? serviceCode, CancellationToken cancellationToken = default) =>
            (await _db.utblFormDocumentRules.AsNoTracking()
                .Where(r => serviceCode == null || r.ServiceCode == serviceCode)
                .OrderBy(r => r.ServiceCode).ThenBy(r => r.SortOrder).ThenBy(r => r.Id)
                .ToListAsync(cancellationToken))
            .Select(ToDto).ToList();

        public async Task<Result<FormDocumentRuleDto>> SaveRuleAsync(FormDocumentRuleDto request, string userId, CancellationToken cancellationToken = default)
        {
            var items = request.Kind == "items";
            var code = Code(request.DocumentCode);
            var problem = string.IsNullOrWhiteSpace(request.ServiceCode) ? "Choose the application type."
                : !items && (code == null || !CodePattern.IsMatch(code)) ? "Give the document a code: lowercase letters, digits and _ (e.g. gst_certificate)."
                : !items && string.IsNullOrWhiteSpace(request.DocumentName) ? "Enter the document's name."
                : items && (string.IsNullOrWhiteSpace(request.ItemsQuestion) || !NamePattern.IsMatch(request.ItemsQuestion.Trim())) ? "Enter the question (its name) whose chosen items name documents."
                : items && string.IsNullOrWhiteSpace(request.ItemsList) ? "Choose the master list of that question."
                : items && !string.IsNullOrWhiteSpace(request.ItemsAttribute) && !NamePattern.IsMatch(request.ItemsAttribute.Trim()) ? "The items' field is a name, e.g. documents."
                : request.Condition?.Contains("</", StringComparison.Ordinal) == true ? "The condition is a form expression, e.g. {applicantType} = 'COMP'."
                : !string.IsNullOrWhiteSpace(request.TemplatePath) && TemplateHref(request.TemplatePath) == null
                    ? "The format to download is a file uploaded here or an https link."
                : null;
            if (problem != null)
                return Result<FormDocumentRuleDto>.Fail(problem);
            if (items && !await _db.utblMstLists.AnyAsync(l => l.Code == request.ItemsList!.Trim(), cancellationToken))
                return Result<FormDocumentRuleDto>.Fail($"There is no master list \"{request.ItemsList}\".");

            var rule = request.Id == null ? null : await _db.utblFormDocumentRules.FirstOrDefaultAsync(r => r.Id == request.Id, cancellationToken);
            if (request.Id != null && rule == null)
                return Result<FormDocumentRuleDto>.Fail("The rule was not found.");
            if (rule == null)
            {
                rule = new utblFormDocumentRule();
                _db.utblFormDocumentRules.Add(rule);
            }

            rule.ServiceCode = request.ServiceCode.Trim();
            rule.DocumentCode = items ? null : code;
            rule.DocumentName = items ? null : request.DocumentName!.Trim();
            rule.Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
            rule.TemplatePath = string.IsNullOrWhiteSpace(request.TemplatePath) ? null : request.TemplatePath.Trim();
            rule.TemplateName = rule.TemplatePath == null || string.IsNullOrWhiteSpace(request.TemplateName) ? null : request.TemplateName.Trim();
            rule.Required = request.Required;
            rule.Condition = string.IsNullOrWhiteSpace(request.Condition) ? null : request.Condition.Trim();
            rule.ItemsQuestion = items ? request.ItemsQuestion!.Trim() : null;
            rule.ItemsList = items ? request.ItemsList!.Trim() : null;
            rule.ItemsAttribute = items && !string.IsNullOrWhiteSpace(request.ItemsAttribute) ? request.ItemsAttribute.Trim() : null;
            rule.SortOrder = request.SortOrder;
            rule.IsActive = request.IsActive;
            rule.LastUpdatedBy = userId;
            rule.TransDate = DateTime.Now;
            await _db.SaveChangesAsync(cancellationToken);
            return Result<FormDocumentRuleDto>.Succeed(ToDto(rule), "Saved.");
        }

        public async Task<Result> DeleteRuleAsync(int id, CancellationToken cancellationToken = default)
        {
            var rule = await _db.utblFormDocumentRules.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);
            if (rule == null)
                return Result.Fail("The rule was not found.");
            _db.utblFormDocumentRules.Remove(rule);
            await _db.SaveChangesAsync(cancellationToken);
            return Result.Succeed("Deleted.");
        }

        // ------------------------------------------------------------------ the form's questions

        public async Task<FormDocumentPreviewDto> PreviewAsync(string serviceCode, CancellationToken cancellationToken = default)
        {
            var (questions, calculated) = await BuildAsync(serviceCode, cancellationToken);
            return new FormDocumentPreviewDto
            {
                QuestionsJson = new JsonArray(questions.Cast<JsonNode?>().ToArray()).ToJsonString(new JsonSerializerOptions { WriteIndented = true }),
                CalculatedValuesJson = new JsonArray(calculated.Cast<JsonNode?>().ToArray()).ToJsonString(new JsonSerializerOptions { WriteIndented = true })
            };
        }

        public async Task<string?> InjectAsync(string? formDefinitionId, string? schemaJson, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(schemaJson) || string.IsNullOrWhiteSpace(formDefinitionId))
                return schemaJson;
            try
            {
                var service = await _services.FindForFormAsync(formDefinitionId, cancellationToken);
                if (service == null || !string.Equals(service.FormId, formDefinitionId, StringComparison.OrdinalIgnoreCase))
                    return schemaJson; // only a form bound to its application type
                var (questions, calculated) = await BuildAsync(service.Code, cancellationToken);
                if (questions.Count == 0 && calculated.Count == 0)
                    return schemaJson;
                if (JsonNode.Parse(schemaJson) is not JsonObject schema)
                    return schemaJson;
                Inject(schema, questions, calculated);
                return schema.ToJsonString();
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException)
            {
                // The form still opens without them
                _logger.LogError(ex, "The documents of form {FormId} could not be added", formDefinitionId);
                return schemaJson;
            }
        }

        /// <summary>Puts the questions into the checklist panel (or a Documents page) and adds the calculated values.</summary>
        internal static void Inject(JsonObject schema, IReadOnlyList<JsonObject> questions, IReadOnlyList<JsonObject> calculated)
        {
            if (calculated.Count > 0)
            {
                var values = schema["calculatedValues"] as JsonArray ?? new JsonArray();
                var existing = values.OfType<JsonObject>().Select(v => v["name"]?.GetValue<string>()).ToHashSet(StringComparer.OrdinalIgnoreCase);
                foreach (var value in calculated.Where(v => !existing.Contains(v["name"]!.GetValue<string>())))
                    values.Add(value.DeepClone());
                schema["calculatedValues"] = values;
            }
            if (questions.Count == 0)
                return;

            var pages = schema["pages"] as JsonArray;
            var panel = pages == null ? FindPanel(schema["elements"] as JsonArray) : pages.OfType<JsonObject>().Select(p => FindPanel(p["elements"] as JsonArray)).FirstOrDefault(p => p != null);
            if (panel != null)
            {
                // Its own questions (e.g. a note) stay first; documents already placed by the form are not repeated
                var elements = panel["elements"] as JsonArray ?? new JsonArray();
                var names = elements.OfType<JsonObject>().Select(e => e["name"]?.GetValue<string>()).ToHashSet(StringComparer.OrdinalIgnoreCase);
                foreach (var question in questions.Where(q => !names.Contains(q["name"]!.GetValue<string>())))
                    elements.Add(question.DeepClone());
                panel["elements"] = elements;
                return;
            }

            var page = new JsonObject
            {
                ["name"] = "documentChecklistPage",
                ["title"] = "Documents",
                ["elements"] = new JsonArray(questions.Select(q => (JsonNode?)q.DeepClone()).ToArray())
            };
            if (pages != null)
                pages.Add(page);
            else
            {
                // A form without pages: its elements become the first page
                schema["pages"] = new JsonArray(new JsonObject { ["name"] = "page1", ["elements"] = schema["elements"]?.DeepClone() ?? new JsonArray() }, page);
                schema.Remove("elements");
            }
        }

        private static JsonObject? FindPanel(JsonArray? elements)
        {
            if (elements == null)
                return null;
            foreach (var element in elements.OfType<JsonObject>())
            {
                if (element["type"]?.GetValue<string>() == "panel" && element[PanelProperty] is JsonValue flag && flag.TryGetValue<bool>(out var on) && on)
                    return element;
                if (FindPanel(element["elements"] as JsonArray) is { } inner)
                    return inner;
            }
            return null;
        }

        private sealed class DocumentNeed
        {
            public string Name = string.Empty;
            public string? TemplatePath;
            public string? TemplateName;
            public string? Description;
            public readonly List<string?> ShownWhen = new();     // null: always
            public readonly List<string?> RequiredWhen = new();  // null: always
        }

        /// <summary>The application type's upload questions and calculated values.</summary>
        internal async Task<(List<JsonObject> Questions, List<JsonObject> Calculated)> BuildAsync(string serviceCode, CancellationToken cancellationToken)
        {
            var rules = await _db.utblFormDocumentRules.AsNoTracking()
                .Where(r => r.ServiceCode == serviceCode && r.IsActive)
                .OrderBy(r => r.SortOrder).ThenBy(r => r.Id)
                .ToListAsync(cancellationToken);
            var needs = new Dictionary<string, DocumentNeed>(StringComparer.OrdinalIgnoreCase);
            var order = new List<string>();
            var calculated = new List<JsonObject>();

            DocumentNeed Need(string code, string name, string? description, string? templatePath = null, string? templateName = null)
            {
                if (!needs.TryGetValue(code, out var need))
                {
                    needs[code] = need = new DocumentNeed { Name = name, Description = description };
                    order.Add(code);
                }
                if (need.TemplatePath == null && TemplateHref(templatePath) != null)
                    (need.TemplatePath, need.TemplateName) = (templatePath!.Trim(), string.IsNullOrWhiteSpace(templateName) ? null : templateName.Trim());
                return need;
            }

            foreach (var rule in rules)
            {
                if (rule.ItemsQuestion == null)
                {
                    if (rule.DocumentCode == null)
                        continue;
                    var need = Need(rule.DocumentCode, rule.DocumentName ?? rule.DocumentCode, rule.Description, rule.TemplatePath, rule.TemplateName);
                    need.ShownWhen.Add(rule.Condition);
                    if (rule.Required)
                        need.RequiredWhen.Add(rule.Condition);
                    continue;
                }

                // Items rule: the documents each chosen item lists, and its yes/no fields
                var list = await _db.utblMstLists.AsNoTracking().FirstOrDefaultAsync(l => l.Code == rule.ItemsList, cancellationToken);
                if (list == null)
                    continue;
                var items = await _db.utblMstListItems.AsNoTracking()
                    .Where(i => i.ListID == list.ListID && i.IsActive && i.AttributesJson != null)
                    .Select(i => new { i.ItemID, i.AttributesJson })
                    .ToListAsync(cancellationToken);
                var attribute = rule.ItemsAttribute ?? DefaultItemsAttribute;
                var flags = new Dictionary<string, List<long>>(StringComparer.Ordinal);
                var byDocument = new Dictionary<string, (string Name, List<long> Required, List<long> Optional)>(StringComparer.OrdinalIgnoreCase);
                var formats = new Dictionary<string, (string? Path, string? Name)>(StringComparer.OrdinalIgnoreCase);

                foreach (var item in items)
                {
                    var fields = MasterItemAttributes.Parse(item.AttributesJson);
                    foreach (var (key, value) in fields)
                    {
                        if (value is JsonValue v && v.TryGetValue<bool>(out var yes))
                        {
                            if (!flags.TryGetValue(key, out var ids))
                                flags[key] = ids = new List<long>();
                            if (yes)
                                ids.Add(item.ItemID);
                        }
                    }
                    if (fields[attribute] is not JsonArray documents)
                        continue;
                    foreach (var document in documents.OfType<JsonObject>())
                    {
                        var code = Code(document["code"]?.ToString());
                        if (code == null || !CodePattern.IsMatch(code))
                            continue;
                        if (!byDocument.TryGetValue(code, out var entry))
                            byDocument[code] = entry = (document["name"]?.ToString() ?? code, new List<long>(), new List<long>());
                        if (!formats.ContainsKey(code) && document["template"]?.ToString() is { Length: > 0 } template)
                            formats[code] = (template, document["templateName"]?.ToString());
                        var required = document["required"] is JsonValue r && r.TryGetValue<bool>(out var req) ? req : rule.Required;
                        (required ? entry.Required : entry.Optional).Add(item.ItemID);
                    }
                }

                foreach (var (code, entry) in byDocument)
                {
                    var format = formats.GetValueOrDefault(code);
                    var need = Need(code, entry.Name, rule.Description, format.Path ?? rule.TemplatePath, format.Path != null ? format.Name : rule.TemplateName);
                    var all = entry.Required.Concat(entry.Optional).Distinct().ToList();
                    need.ShownWhen.Add(And(AnyOf(rule.ItemsQuestion, all), rule.Condition));
                    if (entry.Required.Count > 0)
                        need.RequiredWhen.Add(And(AnyOf(rule.ItemsQuestion, entry.Required), rule.Condition));
                }
                foreach (var (key, ids) in flags)
                    calculated.Add(new JsonObject
                    {
                        ["name"] = $"{rule.ItemsQuestion}_{key}",
                        ["expression"] = ids.Count == 0 ? "false" : AnyOf(rule.ItemsQuestion, ids),
                        ["includeIntoResult"] = false
                    });
            }

            var questions = new List<JsonObject>();
            foreach (var code in order)
            {
                var need = needs[code];
                var question = new JsonObject
                {
                    ["type"] = "file",
                    ["name"] = "doc_" + code,
                    ["title"] = need.Name,
                    ["storeDataAsText"] = false,
                    ["allowMultiple"] = false,
                    ["acceptedTypes"] = ".pdf,.jpg,.jpeg,.png",
                    ["maxSize"] = 10 * 1024 * 1024
                };
                if (!string.IsNullOrWhiteSpace(need.Description))
                    question["description"] = need.Description;
                if (!need.ShownWhen.Contains(null))
                    question["visibleIf"] = Or(need.ShownWhen!);
                if (need.RequiredWhen.Contains(null))
                    question["isRequired"] = true;
                else if (need.RequiredWhen.Count > 0)
                    question["requiredIf"] = Or(need.RequiredWhen!);
                // The prescribed format, above its upload: download, fill, upload
                if (TemplateHref(need.TemplatePath) is { } href)
                {
                    var format = new JsonObject
                    {
                        ["type"] = "html",
                        ["name"] = "doc_" + code + "_format",
                        ["html"] = "<div class=\"small mb-1\"><a href=\"" + WebUtility.HtmlEncode(href) + "\" target=\"_blank\" rel=\"noopener\">"
                            + "<i class=\"fa fa-download me-1\"></i>" + WebUtility.HtmlEncode(need.TemplateName ?? $"Download the format for {need.Name}") + "</a>"
                            + " · fill it in and upload it below.</div>"
                    };
                    if (question["visibleIf"] is JsonNode shown)
                        format["visibleIf"] = shown.DeepClone();
                    questions.Add(format);
                }
                questions.Add(question);
            }
            return (questions, calculated);
        }

        private static string AnyOf(string question, IEnumerable<long> ids) =>
            "{" + question + "} anyof [" + string.Join(", ", ids.Distinct().Select(id => id.ToString(CultureInfo.InvariantCulture))) + "]";

        private static string? And(string? a, string? b) =>
            a == null ? b : b == null ? a : $"({a}) and ({b})";

        private static string Or(IEnumerable<string?> parts)
        {
            var list = parts.Where(p => p != null).Distinct().ToList();
            return list.Count == 1 ? list[0]! : string.Join(" or ", list.Select(p => "(" + p + ")"));
        }

        /// <summary>
        /// The link of a prescribed format: an https address as it is, a stored file through /Files/Serve; null when it
        /// is neither (a relative path with .. or odd characters, another scheme).
        /// </summary>
        internal static string? TemplateHref(string? path)
        {
            var value = path?.Trim();
            if (string.IsNullOrEmpty(value) || value.Length > 500)
                return null;
            if (Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps)
                return uri.AbsoluteUri;
            if (value.Contains("..", StringComparison.Ordinal) || value.Contains("://", StringComparison.Ordinal) || !StoredPath.IsMatch(value))
                return null;
            return "/Files/Serve?path=" + Uri.EscapeDataString(value);
        }

        private static readonly Regex StoredPath = new(@"^/?[A-Za-z0-9_\-./ ]+$", RegexOptions.Compiled);

        private static string? Code(string? code) =>
            string.IsNullOrWhiteSpace(code) ? null : code.Trim().ToLowerInvariant().Replace('-', '_').Replace(' ', '_');

        private static FormDocumentRuleDto ToDto(utblFormDocumentRule r) => new()
        {
            Id = r.Id, ServiceCode = r.ServiceCode, Kind = r.ItemsQuestion == null ? "document" : "items",
            DocumentCode = r.DocumentCode, DocumentName = r.DocumentName, Description = r.Description, Required = r.Required, Condition = r.Condition,
            TemplatePath = r.TemplatePath, TemplateName = r.TemplateName,
            ItemsQuestion = r.ItemsQuestion, ItemsList = r.ItemsList, ItemsAttribute = r.ItemsAttribute, SortOrder = r.SortOrder, IsActive = r.IsActive
        };
    }
}
