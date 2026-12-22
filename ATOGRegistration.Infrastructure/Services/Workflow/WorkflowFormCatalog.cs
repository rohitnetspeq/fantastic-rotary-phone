using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ATOGRegistration.Application.Interfaces;
using ATOGRegistration.Domain.Enums;
using ATOGRegistration.Infrastructure.Data;
using ATOGRegistration.Workflow.Interfaces.Adapters;
using ATOGRegistration.Workflow.Models.Dtos.Adapters;
using System.Text.Json;

namespace ATOGRegistration.Infrastructure.Services.Workflow
{
    /// <summary>Exposes SDMIS form-builder (SurveyJS) forms and their fields to the workflow designer.</summary>
    public class WorkflowFormCatalog : IWorkflowFormCatalog
    {
        // Display-only SurveyJS elements that never hold a value
        /// <summary>Matrix cell types that take the matrix's choices when the column has none of its own.</summary>
        private static readonly HashSet<string> ChoiceCellTypes = new(StringComparer.OrdinalIgnoreCase) { "dropdown", "checkbox", "radiogroup", "tagbox" };

        private static readonly HashSet<string> NonValueTypes = new(StringComparer.OrdinalIgnoreCase) { "html", "image" };

        private readonly ApplicationDbContext _dbContext;
        private readonly IServiceProvider? _services;

        public WorkflowFormCatalog(ApplicationDbContext dbContext, IServiceProvider? services = null)
        {
            _dbContext = dbContext;
            _services = services;
        }

        /// <summary>Application forms (service binding, field lists); officer report forms are listed separately.</summary>
        public async Task<IReadOnlyList<LookupItem>> GetFormsAsync(CancellationToken cancellationToken = default)
        {
            return await _dbContext.utblFormBuilderFormDefinitions
                .AsNoTracking()
                .Where(f => f.Status != FormStatus.Archived && f.Audience == FormAudience.Applicant)
                .OrderBy(f => f.Name)
                .Select(f => new LookupItem { Value = f.Id, Text = f.Name + " (v" + f.Version + ")" })
                .ToListAsync(cancellationToken);
        }

        public async Task<IReadOnlyList<FormFieldInfo>> GetFieldsAsync(string formId, CancellationToken cancellationToken = default)
        {
            var schemaJson = await _dbContext.utblFormBuilderFormDefinitions
                .AsNoTracking()
                .Where(f => f.Id == formId)
                .Select(f => f.SchemaJson)
                .FirstOrDefaultAsync(cancellationToken);

            if (string.IsNullOrWhiteSpace(schemaJson))
                return Array.Empty<FormFieldInfo>();

            // With the documents its application type asks for (doc_<code> uploads from Configuration → Documents).
            // Resolved here: the checklist depends on the workflow's service catalog (a constructor cycle otherwise).
            if (_services?.GetService<IFormDocumentChecklist>() is { } documents)
                schemaJson = await documents.InjectAsync(formId, schemaJson, cancellationToken) ?? schemaJson;

            using var document = JsonDocument.Parse(schemaJson);
            var fields = new List<FormFieldInfo>();
            var root = document.RootElement;

            if (root.TryGetProperty("pages", out var pages) && pages.ValueKind == JsonValueKind.Array)
            {
                foreach (var page in pages.EnumerateArray())
                    CollectFields(page, fields, IsFilledLater(page));
            }
            else
            {
                CollectFields(root, fields, false);
            }

            return fields;
        }

        /// <summary>Officer report forms (Workflows → Report forms).</summary>
        public async Task<IReadOnlyList<LookupItem>> GetStageFormsAsync(CancellationToken cancellationToken = default)
        {
            var forms = await _dbContext.utblFormBuilderFormDefinitions
                .AsNoTracking()
                .Where(f => f.Status != FormStatus.Archived && f.Audience == FormAudience.OfficerReport)
                .OrderBy(f => f.Name)
                .Select(f => new { f.Id, f.Name, f.Version })
                .ToListAsync(cancellationToken);

            return forms.Select(f => new LookupItem { Value = f.Id, Text = $"{f.Name} (v{f.Version})" }).ToList();
        }

        public Task<bool> IsVisibleToApplicantAsync(string formId, CancellationToken cancellationToken = default) =>
            _dbContext.utblFormBuilderFormDefinitions
                .AsNoTracking()
                .AnyAsync(f => f.Id == formId && f.Audience == FormAudience.OfficerReport && f.ApplicantCanView, cancellationToken);

        /// <summary>
        /// Whoever may act at the step fills its report form (the step's assignment decides), so no extra roles: an empty
        /// list for a report form, null for any other form.
        /// </summary>
        public async Task<IReadOnlyList<string>?> GetStageFormRolesAsync(string formId, CancellationToken cancellationToken = default)
        {
            var isReport = await _dbContext.utblFormBuilderFormDefinitions
                .AsNoTracking()
                .AnyAsync(f => f.Id == formId && f.Audience == FormAudience.OfficerReport, cancellationToken);

            return isReport ? Array.Empty<string>() : null;
        }

        /// <summary>
        /// A published version (utblFormBuilderFormVersions): the one asked for, else the latest. A form never published
        /// gives its working copy (no version). Unpublished edits are not shown to officers until published.
        /// </summary>
        public async Task<FormSchema?> GetSchemaAsync(string formId, int? version = null, CancellationToken cancellationToken = default)
        {
            var form = await _dbContext.utblFormBuilderFormDefinitions
                .AsNoTracking()
                .Where(f => f.Id == formId)
                .Select(f => new { f.Name, f.SchemaJson })
                .FirstOrDefaultAsync(cancellationToken);
            if (form == null)
                return null;

            var versions = _dbContext.utblFormBuilderFormVersions.AsNoTracking().Where(v => v.FormDefinitionId == formId);
            var published = version != null
                ? await versions.Where(v => v.VersionNumber == version).Select(v => new { v.VersionNumber, v.SchemaJson }).FirstOrDefaultAsync(cancellationToken)
                : null;
            published ??= await versions.OrderByDescending(v => v.VersionNumber).Select(v => new { v.VersionNumber, v.SchemaJson }).FirstOrDefaultAsync(cancellationToken);

            if (published != null && !string.IsNullOrWhiteSpace(published.SchemaJson))
                return new FormSchema(form.Name, published.SchemaJson, published.VersionNumber);
            return string.IsNullOrWhiteSpace(form.SchemaJson) ? null : new FormSchema(form.Name, form.SchemaJson, null);
        }

        /// <summary>
        /// Walks "elements" recursively; panels contribute their children, not themselves. A field is filled later when
        /// it or a panel / page around it is marked so (form builder property "filledLater").
        /// </summary>
        private static void CollectFields(JsonElement container, List<FormFieldInfo> fields, bool filledLater, string property = "elements")
        {
            if (!container.TryGetProperty(property, out var elements) || elements.ValueKind != JsonValueKind.Array)
                return;

            foreach (var element in elements.EnumerateArray())
            {
                var type = GetString(element, "type") ?? string.Empty;

                if (type.Equals("panel", StringComparison.OrdinalIgnoreCase))
                {
                    CollectFields(element, fields, filledLater || IsFilledLater(element));
                    continue;
                }

                var name = GetString(element, "name");
                if (string.IsNullOrEmpty(name) || NonValueTypes.Contains(type))
                    continue;

                fields.Add(new FormFieldInfo
                {
                    Name = name,
                    Title = GetLocalizedString(element, "title") ?? name,
                    Type = type,
                    Choices = GetChoices(element),
                    InputType = GetString(element, "inputType"),
                    FilledLater = filledLater || IsFilledLater(element),
                    JurisdictionLevel = GetString(element, "jurisdictionLevel"),
                    Columns = GetColumns(element, type),
                    Rows = type.Equals("matrix", StringComparison.OrdinalIgnoreCase) || type.Equals("matrixdropdown", StringComparison.OrdinalIgnoreCase)
                        ? GetChoices(element, "rows") : Array.Empty<LookupItem>()
                });
            }
        }

        /// <summary>
        /// The questions of each row: a dynamic panel's template questions, or a matrix's columns (a column without its
        /// own type or choices takes the matrix's).
        /// </summary>
        private static IReadOnlyList<FormFieldInfo> GetColumns(JsonElement element, string type)
        {
            if (type.Equals("paneldynamic", StringComparison.OrdinalIgnoreCase))
            {
                var template = new List<FormFieldInfo>();
                CollectFields(element, template, false, "templateElements");
                return template;
            }

            if (!type.StartsWith("matrix", StringComparison.OrdinalIgnoreCase)
                || !element.TryGetProperty("columns", out var columns) || columns.ValueKind != JsonValueKind.Array)
                return Array.Empty<FormFieldInfo>();

            var cellType = GetString(element, "cellType") ?? "dropdown";
            var matrixChoices = GetChoices(element);
            var result = new List<FormFieldInfo>();
            foreach (var column in columns.EnumerateArray())
            {
                var name = column.ValueKind == JsonValueKind.Object ? GetString(column, "name") : column.ValueKind == JsonValueKind.String ? column.GetString() : null;
                if (string.IsNullOrEmpty(name))
                    continue;
                var choices = column.ValueKind == JsonValueKind.Object ? GetChoices(column) : Array.Empty<LookupItem>();
                var columnType = (column.ValueKind == JsonValueKind.Object ? GetString(column, "cellType") : null) ?? cellType;
                result.Add(new FormFieldInfo
                {
                    Name = name,
                    Title = (column.ValueKind == JsonValueKind.Object ? GetLocalizedString(column, "title") : null) ?? name,
                    Type = columnType,
                    Choices = choices.Count > 0 || !ChoiceCellTypes.Contains(columnType) ? choices : matrixChoices,
                    InputType = column.ValueKind == JsonValueKind.Object ? GetString(column, "inputType") : null
                });
            }
            return result;
        }

        private static bool IsFilledLater(JsonElement element) =>
            element.ValueKind == JsonValueKind.Object
            && element.TryGetProperty("filledLater", out var value) && value.ValueKind == JsonValueKind.True;

        private static IReadOnlyList<LookupItem> GetChoices(JsonElement element, string property = "choices")
        {
            if (!element.TryGetProperty(property, out var choices) || choices.ValueKind != JsonValueKind.Array)
                return Array.Empty<LookupItem>();

            var items = new List<LookupItem>();
            foreach (var choice in choices.EnumerateArray())
            {
                if (choice.ValueKind == JsonValueKind.Object)
                {
                    var value = choice.TryGetProperty("value", out var v) ? v.ToString() : string.Empty;
                    items.Add(new LookupItem { Value = value, Text = GetLocalizedString(choice, "text") ?? value });
                }
                else
                {
                    var value = choice.ToString();
                    items.Add(new LookupItem { Value = value, Text = value });
                }
            }
            return items;
        }

        private static string? GetString(JsonElement element, string property)
        {
            return element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
                ? value.GetString()
                : null;
        }

        /// <summary>SurveyJS titles are either a string or a locale map such as { "default": "...", "hi": "..." }.</summary>
        private static string? GetLocalizedString(JsonElement element, string property)
        {
            if (!element.TryGetProperty(property, out var value))
                return null;

            if (value.ValueKind == JsonValueKind.String)
                return value.GetString();

            if (value.ValueKind == JsonValueKind.Object)
            {
                if (value.TryGetProperty("default", out var fallback) && fallback.ValueKind == JsonValueKind.String)
                    return fallback.GetString();

                foreach (var locale in value.EnumerateObject())
                {
                    if (locale.Value.ValueKind == JsonValueKind.String)
                        return locale.Value.GetString();
                }
            }

            return null;
        }
    }
}
