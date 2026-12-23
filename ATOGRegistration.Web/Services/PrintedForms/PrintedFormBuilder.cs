using ATOGRegistration.Application.DTOs;
using ATOGRegistration.Shared.Models;
using ATOGRegistration.Http.Abstractions;
using ATOGRegistration.Web.Models.PrintedForms;
using ATOGRegistration.Web.Models.Certificates;
using ATOGRegistration.Web.Services.Branding;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace ATOGRegistration.Web.Services.PrintedForms
{
    /// <summary>
    /// Lays out a saved form for printing from its SurveyJS schema and answers: pages, panels, repeated panels, grids,
    /// choices by their text (master-list answers by their names), yes/no, dates, uploaded file names and drawn
    /// signatures. Used for officer reports and the applicant's form alike (Views/Shared/PrintedForm).
    /// </summary>
    public interface IPrintedFormBuilder
    {
        Task<PrintedFormModel> BuildAsync(string title, string schemaJson, string? dataJson, FormPrintSettingsDto settings);

        /// <summary>
        /// Once the details are in: a form printed with a template gets it filled in (by the API, then made safe); if
        /// that fails the standard layout is printed. A view layout is picked by the page itself.
        /// </summary>
        Task ApplyLayoutAsync(PrintedFormModel model);

        /// <summary>Just the answers, one section per page (no branding): e.g. a saved report shown on the application page.</summary>
        Task<List<PrintedSection>> BuildSectionsAsync(string schemaJson, string? dataJson, bool showPageTitles = true, bool showUnanswered = false);

        /// <summary>The names a template is filled in with (<see cref="PrintedFormTemplateModel"/>), with the application's other forms.</summary>
        Task<JsonObject> TemplateModelAsync(PrintedFormModel model);

        /// <summary>
        /// The application's forms the viewer may see, for a template (forms.&lt;form&gt;): the applicant's forms, then the
        /// latest saved copy of each report form (read through the workflow panel, so as visible there). Those that
        /// cannot be read are left out.
        /// </summary>
        Task<List<PrintedOtherForm>> ApplicationFormsAsync(string subjectId);

        /// <summary>Application number, service and submission date (application.*); none when the application cannot be read.</summary>
        Task<List<PrintedDetail>> ApplicationDetailsAsync(string subjectId, string? savedWith = null);
    }

    public class PrintedFormBuilder : IPrintedFormBuilder
    {
        private static readonly Regex ListParameter = new(@"[?&]list=([^&]*)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private readonly IHttpService _httpService;
        private readonly IBrandingProvider _branding;
        private readonly ILogger<PrintedFormBuilder> _logger;

        public PrintedFormBuilder(IHttpService httpService, IBrandingProvider branding, ILogger<PrintedFormBuilder> logger)
        {
            _httpService = httpService;
            _branding = branding;
            _logger = logger;
        }

        public async Task<PrintedFormModel> BuildAsync(string title, string schemaJson, string? dataJson, FormPrintSettingsDto settings)
        {
            var model = new PrintedFormModel
            {
                Title = string.IsNullOrWhiteSpace(settings.Title) ? title : settings.Title!,
                Settings = settings,
                Branding = await _branding.GetAsync(),
                SchemaJson = schemaJson,
                DataJson = dataJson
            };
            if (model.Branding.HasLogo && await _branding.GetLogoAsync() is { Content.Length: > 0 } logo)
                model.LogoDataUri = $"data:{logo.ContentType};base64,{Convert.ToBase64String(logo.Content)}";

            model.Pages = await BuildSectionsAsync(schemaJson, dataJson, settings.ShowPageTitles, settings.ShowUnanswered);
            return model;
        }

        public async Task ApplyLayoutAsync(PrintedFormModel model)
        {
            var settings = model.Settings;
            if (settings.Layout != PrintLayouts.Template || string.IsNullOrWhiteSpace(model.FormId))
                return;

            try
            {
                var response = await _httpService.PostAsync<ApiResponseDto<RenderedPrintTemplateDto>>("api/workflow/report-forms/print/render",
                    new RenderPrintTemplateDto { FormId = model.FormId, Audience = settings.Audience, Model = await TemplateModelAsync(model) });
                if (response is { Success: true, Data: not null })
                {
                    model.TemplateHtml = DocumentTemplateHtml.Safe(response.Data.Html);
                    model.TemplateCss = DocumentTemplateHtml.Css(response.Data.Css);
                    return;
                }
                _logger.LogWarning("The print template of form {FormId} was not filled in ({Message}): printed with the standard layout",
                    model.FormId, response?.Message);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
            {
                _logger.LogWarning(ex, "The print template of form {FormId} could not be filled in: printed with the standard layout", model.FormId);
            }
        }

        public async Task<JsonObject> TemplateModelAsync(PrintedFormModel model)
        {
            var everything = await BuildSectionsAsync(model.SchemaJson, model.DataJson, model.Settings.ShowPageTitles, showUnanswered: true);
            if (model.Forms == null && !string.IsNullOrWhiteSpace(model.SubjectId))
                model.Forms = await ApplicationFormsAsync(model.SubjectId!);
            return PrintedFormTemplateModel.Build(model, everything);
        }

        public async Task<List<PrintedOtherForm>> ApplicationFormsAsync(string subjectId)
        {
            var forms = new List<PrintedOtherForm>();
            var id = Uri.EscapeDataString(subjectId);
            var application = await OptionalAsync<ApplicationDto>($"api/applications/getapplicationById/{id}", subjectId);
            var applicantForms = application is { Success: true, Data: not null } ? application.Data.Forms : new List<ApplicationFormDto>();
            var main = applicantForms.OrderByDescending(f => f.CreatesApplication).ThenBy(f => f.Order).FirstOrDefault()?.FormDefinitionId;
            foreach (var applicantForm in applicantForms.Where(f => !string.IsNullOrEmpty(f.FormDefinitionId)).GroupBy(f => f.FormDefinitionId).Select(g => g.First()))
            {
                var response = await OptionalAsync<FormEditDto>(
                    $"api/formsubmissions/getformforedit/{Uri.EscapeDataString(applicantForm.FormDefinitionId)}/{id}", subjectId);
                if (response is not { Success: true, Data: { } form })
                    continue;
                forms.Add(new PrintedOtherForm
                {
                    FormId = applicantForm.FormDefinitionId,
                    Name = string.IsNullOrWhiteSpace(applicantForm.FormName) ? form.Name : applicantForm.FormName,
                    Title = form.Name,
                    IsMainApplicationForm = applicantForm.FormDefinitionId == main,
                    Sections = await BuildSectionsAsync(form.SchemaJson, form.DataJson, showUnanswered: true),
                    SchemaJson = form.SchemaJson,
                    DataJson = form.DataJson,
                    SavedOn = applicantForm.SubmittedOn ?? applicantForm.CompletedOn
                });
            }

            // The latest saved copy of each report form the viewer may see
            var panel = await OptionalAsync<WorkflowPanelDto?>($"api/workflow/tasks/subject/{id}/panel", subjectId);
            var reports = panel is { Success: true, Data: not null } ? panel.Data.History.Where(h => h.StageForm != null) : Enumerable.Empty<WorkflowHistoryEntryDto>();
            foreach (var entry in reports.GroupBy(h => h.StageForm!.FormId).Select(g => g.OrderByDescending(h => h.PerformedOn).ThenByDescending(h => h.Id).First()))
            {
                var report = entry.StageForm!;
                forms.Add(new PrintedOtherForm
                {
                    FormId = report.FormId,
                    Name = string.IsNullOrWhiteSpace(report.FormName) ? report.Title : report.FormName!,
                    Title = report.Title,
                    IsReport = true,
                    Sections = await BuildSectionsAsync(report.SchemaJson, report.DataJson, showUnanswered: true),
                    SchemaJson = report.SchemaJson,
                    DataJson = report.DataJson,
                    SavedBy = entry.ActorName,
                    SavedOn = entry.PerformedOn
                });
            }
            return forms;
        }

        /// <summary>A read for a template's other forms: null when it fails or is not allowed (that form is left out).</summary>
        private async Task<ApiResponseDto<T>?> OptionalAsync<T>(string url, string subjectId)
        {
            try
            {
                return await _httpService.GetAsync<ApiResponseDto<T>>(url);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException
                || ex is Middleware.UnauthorizedApiException { SessionEnded: false })
            {
                _logger.LogWarning(ex, "A form of application {SubjectId} could not be read for a print template ({Url})", subjectId, url);
                return null;
            }
        }

        public async Task<List<PrintedDetail>> ApplicationDetailsAsync(string subjectId, string? savedWith = null)
        {
            var details = new List<PrintedDetail>();
            var application = await _httpService.GetAsync<ApiResponseDto<ApplicationDto>>($"api/applications/getapplicationById/{Uri.EscapeDataString(subjectId)}");
            if (application is { Success: true, Data: not null })
            {
                var a = application.Data;
                details.Add(new PrintedDetail("Application no.", a.ApplicationNumber, "number"));
                details.Add(new PrintedDetail("Service", a.ApplicationType, "service"));
                if ((a.SubmittedOn ?? a.SubmittedDate) is { } submitted)
                    details.Add(new PrintedDetail("Submitted on", submitted.ToLocalTime().ToString("dd/MM/yyyy"), "submittedOn"));
            }
            if (!string.IsNullOrWhiteSpace(savedWith))
                details.Add(new PrintedDetail("Saved with", savedWith!, "savedWith"));
            return details;
        }

        public async Task<List<PrintedSection>> BuildSectionsAsync(string schemaJson, string? dataJson, bool showPageTitles = true, bool showUnanswered = false)
        {
            var sections = new List<PrintedSection>();
            var schema = ParseObject(schemaJson);
            var data = ParseObject(dataJson);
            var walk = new Walk();

            var pages = schema["pages"] as JsonArray
                ?? new JsonArray(new JsonObject { ["elements"] = schema["elements"]?.DeepClone() });
            foreach (var page in pages.OfType<JsonObject>())
            {
                if (IsHidden(page))
                    continue;
                sections.Add(new PrintedSection
                {
                    Title = showPageTitles ? Text(page["title"]) : null,
                    Items = Elements(page["elements"] as JsonArray, data, walk)
                });
            }

            await ApplyMasterNamesAsync(walk);

            if (!showUnanswered)
            {
                foreach (var page in sections)
                    Prune(page.Items);
                sections.RemoveAll(p => p.Items.Count == 0);
            }
            return sections;
        }

        // ------------------------------------------------------------------ elements

        /// <summary>Master-list answers seen while walking (ids), filled with their names afterwards.</summary>
        private sealed class Walk
        {
            public List<(string List, List<string> Ids, Action<string> Apply)> Masters { get; } = new();
        }

        private static List<PrintedItem> Elements(JsonArray? elements, JsonObject data, Walk walk)
        {
            var items = new List<PrintedItem>();
            foreach (var element in (elements ?? new JsonArray()).OfType<JsonObject>())
            {
                if (IsHidden(element))
                    continue;
                var item = Element(element, data, walk);
                if (item != null)
                    items.Add(item);
            }
            return items;
        }

        private static PrintedItem? Element(JsonObject element, JsonObject data, Walk walk)
        {
            var item = ElementItem(element, data, walk);
            if (item != null)
                item.Name ??= ValueName(element);
            return item;
        }

        private static PrintedItem? ElementItem(JsonObject element, JsonObject data, Walk walk)
        {
            var type = Str(element["type"]) ?? "text";
            var label = Label(element);
            var value = data[ValueName(element)];

            switch (type)
            {
                case "html":
                case "image":
                    return null;

                case "panel":
                    return new PrintedItem { Kind = PrintedItemKind.Group, Label = Text(element["title"]) ?? string.Empty, Children = Elements(element["elements"] as JsonArray, data, walk) };

                case "paneldynamic":
                {
                    var item = new PrintedItem { Kind = PrintedItemKind.Repeat, Label = label };
                    foreach (var entry in (value as JsonArray ?? new JsonArray()).OfType<JsonObject>())
                        item.Entries.Add(Elements(element["templateElements"] as JsonArray, entry, walk));
                    return item;
                }

                case "multipletext":
                {
                    var item = new PrintedItem { Kind = PrintedItemKind.Group, Label = label };
                    var answers = value as JsonObject ?? new JsonObject();
                    foreach (var field in (element["items"] as JsonArray ?? new JsonArray()).OfType<JsonObject>())
                    {
                        var name = Str(field["name"]) ?? string.Empty;
                        item.Children.Add(new PrintedItem { Label = Text(field["title"]) ?? name, Name = name, Text = Plain(answers[name]) });
                    }
                    return item;
                }

                case "matrix":
                {
                    // One choice per row: row | chosen column
                    var item = new PrintedItem { Kind = PrintedItemKind.Table, Label = label, Columns = new List<string> { string.Empty, "Answer" } };
                    var answers = value as JsonObject ?? new JsonObject();
                    foreach (var row in Choices(element["rows"]))
                    {
                        if (answers[row.Value] is { } chosen)
                            item.Rows.Add(new List<string> { row.Text, ChoiceText(element["columns"], Plain(chosen)) ?? string.Empty });
                    }
                    return item;
                }

                case "matrixdropdown":
                case "matrixdynamic":
                    return Grid(element, type, label, value, walk);

                default:
                    return Answer(element, type, label, value, data, walk);
            }
        }

        /// <summary>A grid with cells per column: fixed rows (matrixdropdown, keyed by row) or added rows (matrixdynamic).</summary>
        private static PrintedItem Grid(JsonObject element, string type, string label, JsonNode? value, Walk walk)
        {
            var columns = (element["columns"] as JsonArray ?? new JsonArray()).OfType<JsonObject>().Where(c => !IsHidden(c)).ToList();
            var item = new PrintedItem { Kind = PrintedItemKind.Table, Label = label };
            var fixedRows = type == "matrixdropdown";
            if (fixedRows)
                item.Columns.Add(string.Empty);
            item.Columns.AddRange(columns.Select(c => Text(c["title"]) ?? Str(c["name"]) ?? string.Empty));

            IEnumerable<(string? Heading, JsonObject Cells)> rows = fixedRows
                ? Choices(element["rows"]).Select(r => ((string?)r.Text, (value as JsonObject)?[r.Value] as JsonObject ?? new JsonObject()))
                    .Where(r => r.Item2.Count > 0)
                : (value as JsonArray ?? new JsonArray()).OfType<JsonObject>().Select(r => ((string?)null, r));

            foreach (var (heading, cells) in rows)
            {
                var row = new List<string>();
                if (fixedRows)
                    row.Add(heading ?? string.Empty);
                foreach (var column in columns)
                {
                    // A column takes the grid's cell type and choices unless it has its own
                    var cell = new JsonObject
                    {
                        ["type"] = Str(column["cellType"]) is { Length: > 0 } t && t != "default" ? t : Str(element["cellType"]) ?? "dropdown",
                        ["choices"] = (column["choices"] ?? element["choices"])?.DeepClone(),
                        ["choicesByUrl"] = column["choicesByUrl"]?.DeepClone(),
                        ["labelTrue"] = column["labelTrue"]?.DeepClone(),
                        ["labelFalse"] = column["labelFalse"]?.DeepClone(),
                        ["inputType"] = column["inputType"]?.DeepClone()
                    };
                    var index = row.Count;
                    row.Add(string.Empty);
                    var answer = Answer(cell, Str(cell["type"])!, string.Empty, cells[Str(column["name"]) ?? string.Empty], cells, walk,
                        text => row[index] = text);
                    row[index] = answer.Files.Count > 0 ? string.Join(", ", answer.Files) : answer.Text ?? string.Empty;
                }
                item.Rows.Add(row);
            }
            return item;
        }

        /// <param name="apply">Where a master-list answer's names go once known (default: the item's text).</param>
        private static PrintedItem Answer(JsonObject element, string type, string label, JsonNode? value, JsonObject data, Walk walk, Action<string>? apply = null)
        {
            var item = new PrintedItem { Kind = PrintedItemKind.Answer, Label = label };
            apply ??= text => item.Text = text;
            if (value == null)
                return item;

            switch (type)
            {
                case "boolean":
                {
                    var on = value.GetValueKind() == JsonValueKind.True
                        || (element["valueTrue"] != null && Plain(element["valueTrue"]) == Plain(value));
                    item.Text = on ? Text(element["labelTrue"]) ?? "Yes" : Text(element["labelFalse"]) ?? "No";
                    return item;
                }

                case "file":
                    foreach (var file in value is JsonArray files ? files : new JsonArray(value.DeepClone()))
                    {
                        item.Files.Add(file is JsonObject f ? Str(f["name"]) ?? "File" : "File");
                        // Where it can be opened on screen (an uploaded file's address; not embedded content)
                        var content = file is JsonObject withContent ? Str(withContent["content"]) : null;
                        item.FileUrls.Add(content != null && (content.StartsWith('/') || content.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) ? content : null);
                    }
                    return item;

                case "signaturepad":
                    if (Str(value) is { } image && image.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase))
                        item.ImageSrc = image;
                    return item;

                case "dropdown":
                case "radiogroup":
                case "checkbox":
                case "tagbox":
                case "imagepicker":
                case "ranking":
                case "rating":
                {
                    var values = value is JsonArray many ? many.Select(Plain).Where(v => v != null).Cast<string>().ToList()
                        : Plain(value) is { } one ? new List<string> { one } : new List<string>();
                    var masterList = MasterList(element);
                    if (masterList != null)
                    {
                        item.Text = string.Join(", ", values);
                        walk.Masters.Add((masterList, values, apply));
                        return item;
                    }

                    var other = Plain(data[ValueName(element) + "-Comment"]);
                    var texts = values.Select(v => v == "other" && !string.IsNullOrEmpty(other) ? $"Other: {other}"
                        : ChoiceText(type == "rating" ? element["rateValues"] : element["choices"], v) ?? v).ToList();
                    item.Text = type == "ranking"
                        ? string.Join("; ", texts.Select((t, i) => $"{i + 1}. {t}"))
                        : string.Join(", ", texts);
                    return item;
                }

                default:
                    item.Text = Str(element["inputType"]) switch
                    {
                        "date" => Date(value, "dd/MM/yyyy"),
                        "datetime-local" => Date(value, "dd/MM/yyyy HH:mm"),
                        _ => Plain(value)
                    };
                    return item;
            }
        }

        // ------------------------------------------------------------------ master lists

        private static string? MasterList(JsonObject element)
        {
            var url = Str((element["choicesByUrl"] as JsonObject)?["url"]);
            var match = url == null ? null : ListParameter.Match(url);
            return match is { Success: true } && match.Groups[1].Value.Length > 0 ? Uri.UnescapeDataString(match.Groups[1].Value) : null;
        }

        /// <summary>Master-list answers are ids: their names, from the same lookup the form uses.</summary>
        private async Task ApplyMasterNamesAsync(Walk walk)
        {
            foreach (var group in walk.Masters.GroupBy(m => m.List, StringComparer.OrdinalIgnoreCase))
            {
                var ids = group.SelectMany(m => m.Ids).Where(v => long.TryParse(v, out _)).Distinct().Take(200).ToList();
                var names = new Dictionary<string, string>();
                if (ids.Count > 0)
                {
                    try
                    {
                        var response = await _httpService.GetAsync<ApiResponseDto<List<MasterChoiceDto>>>(
                            $"api/masterlists/choices/{Uri.EscapeDataString(group.Key)}/names?ids=" + Uri.EscapeDataString(string.Join(",", ids)));
                        if (response is { Success: true, Data: not null })
                            names = response.Data.ToDictionary(c => c.Id.ToString(CultureInfo.InvariantCulture), c => c.Name);
                    }
                    catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
                    {
                        _logger.LogWarning(ex, "Names of master list {List} could not be read for a printed form; ids are printed", group.Key);
                    }
                }
                foreach (var (_, values, apply) in group)
                    apply(string.Join(", ", values.Select(v => names.GetValueOrDefault(v) ?? v)));
            }
        }

        // ------------------------------------------------------------------ helpers

        private static void Prune(List<PrintedItem> items)
        {
            foreach (var item in items)
            {
                Prune(item.Children);
                foreach (var entry in item.Entries)
                    Prune(entry);
            }
            items.RemoveAll(i => i.IsEmpty);
        }

        private static bool IsHidden(JsonObject element) => element["visible"]?.GetValueKind() == JsonValueKind.False;

        private static string ValueName(JsonObject element) => Str(element["valueName"]) is { Length: > 0 } v ? v : Str(element["name"]) ?? string.Empty;

        private static string Label(JsonObject element) => Text(element["title"]) ?? Str(element["name"]) ?? string.Empty;

        /// <summary>A text or a localised text ({ "default": …, "en": … }).</summary>
        private static string? Text(JsonNode? node) => node switch
        {
            JsonValue => Plain(node),
            JsonObject texts => Plain(texts["default"]) ?? Plain(texts["en"]) ?? texts.Select(t => Plain(t.Value)).FirstOrDefault(t => t != null),
            _ => null
        } is { Length: > 0 } text ? text : null;

        private static IEnumerable<(string Value, string Text)> Choices(JsonNode? choices)
        {
            foreach (var choice in choices as JsonArray ?? new JsonArray())
            {
                if (choice is JsonObject c)
                {
                    var value = Plain(c["value"]) ?? string.Empty;
                    yield return (value, Text(c["text"]) ?? value);
                }
                else if (Plain(choice) is { } plain)
                    yield return (plain, plain);
            }
        }

        private static string? ChoiceText(JsonNode? choices, string? value) =>
            value == null ? null : Choices(choices).Where(c => c.Value == value).Select(c => c.Text).FirstOrDefault();

        private static string? Str(JsonNode? node) =>
            node is JsonValue v && v.GetValueKind() == JsonValueKind.String ? v.GetValue<string>() : null;

        /// <summary>A scalar as text (numbers as written); objects and lists as JSON.</summary>
        private static string? Plain(JsonNode? node) => node?.GetValueKind() switch
        {
            null or JsonValueKind.Null or JsonValueKind.Undefined => null,
            JsonValueKind.String => node.GetValue<string>(),
            JsonValueKind.True => "Yes",
            JsonValueKind.False => "No",
            JsonValueKind.Number => node.ToJsonString(),
            _ => node.ToJsonString()
        };

        private static string? Date(JsonNode value, string format) =>
            Plain(value) is { } text && DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                ? date.ToString(format, CultureInfo.InvariantCulture)
                : Plain(value);

        private static JsonObject ParseObject(string? json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return new JsonObject();
            try
            {
                return JsonNode.Parse(json) as JsonObject ?? new JsonObject();
            }
            catch (JsonException)
            {
                return new JsonObject();
            }
        }
    }
}
