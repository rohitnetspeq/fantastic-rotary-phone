using ATOGRegistration.Web.Models.PrintedForms;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ATOGRegistration.Web.Services.PrintedForms
{
    /// <summary>
    /// The names a printed form's template uses (Admin → Workflows → Report forms → Print / PDF → Template):
    /// <list type="bullet">
    /// <item><c>title</c>, <c>audience</c> (applicant | officer), <c>printedOn</c>, <c>intro</c>, <c>footer</c>,
    /// <c>savedBy</c>, <c>savedOn</c>, <c>signatures</c> (captions).</item>
    /// <item><c>site.name</c>, <c>site.shortName</c>, <c>site.department</c>, <c>site.logo</c> (an image address).</item>
    /// <item><c>application.number</c>, <c>.service</c>, <c>.applicant</c>, <c>.status</c>, <c>.district</c>, <c>.block</c>,
    /// <c>.gpu</c>, <c>.submittedOn</c>, <c>.savedWith</c> (those known), and <c>details</c> ([{ label, value }]).</item>
    /// <item><c>answers.&lt;question&gt;</c>: the answer as printed (choices by their text, master lists by their names,
    /// dates as dd/MM/yyyy, a drawn signature as an image address, files by their names); a grid is
    /// { columns, rows }, a repeated panel a list of entries; <c>labels.&lt;question&gt;</c>: its title.</item>
    /// <item><c>pages</c>: [{ title, items: [{ name, label, kind, text, image, files, children, columns, rows, entries }] }],
    /// as the standard layout prints them; <c>data</c>: the stored answers as they are (ids, raw values).</item>
    /// <item><c>forms.&lt;form&gt;</c>: every other form of the application the viewer may see — the applicant's forms and
    /// the latest saved copy of each report form — by its name made a key (<see cref="Key"/>, e.g. forms.site_inspection)
    /// and by its id (forms["id"]): { title, kind (application | report), answers, labels, data, savedBy, savedOn };
    /// <c>applicationForm</c>: the applicant's main form the same way.</item>
    /// </list>
    /// </summary>
    public static class PrintedFormTemplateModel
    {
        /// <param name="allSections">Every question, answered or not, so a template may name any of them.</param>
        /// <param name="forms">The application's forms (<see cref="PrintedFormModel.Forms"/>).</param>
        public static JsonObject Build(PrintedFormModel model, IEnumerable<PrintedSection> allSections, IEnumerable<PrintedOtherForm>? forms = null)
        {
            var answers = new JsonObject();
            var labels = new JsonObject();
            foreach (var section in allSections)
                Collect(section.Items, answers, labels);

            var application = new JsonObject();
            foreach (var detail in model.Details.Where(d => !string.IsNullOrEmpty(d.Key)))
                application[detail.Key!] = detail.Value;

            var settings = model.Settings;
            return new JsonObject
            {
                ["title"] = model.Title,
                ["audience"] = settings.Audience,
                ["printedOn"] = Iso(model.PrintedOn),
                ["intro"] = settings.IntroText,
                ["footer"] = settings.FooterText,
                ["savedBy"] = model.SavedBy,
                ["savedOn"] = model.SavedOn == null ? null : Iso(model.SavedOn.Value.ToLocalTime()),
                ["signatures"] = new JsonArray(settings.SignatureLines.Select(s => (JsonNode?)s).ToArray()),
                ["site"] = new JsonObject
                {
                    ["name"] = model.Branding.FullName ?? model.Branding.ShortName,
                    ["shortName"] = model.Branding.ShortName,
                    ["department"] = model.Branding.DepartmentName,
                    ["logo"] = model.LogoDataUri
                },
                ["application"] = application,
                ["details"] = new JsonArray(model.Details.Select(d => (JsonNode?)new JsonObject { ["label"] = d.Label, ["value"] = d.Value }).ToArray()),
                ["answers"] = answers,
                ["labels"] = labels,
                ["pages"] = new JsonArray(model.Pages.Select(p => (JsonNode?)new JsonObject
                {
                    ["title"] = p.Title,
                    ["items"] = Items(p.Items)
                }).ToArray()),
                ["data"] = Parse(model.DataJson),
                ["forms"] = Forms(forms ?? model.Forms ?? new List<PrintedOtherForm>(), out var main),
                ["applicationForm"] = main
            };
        }

        /// <summary>A form's name as templates write it: lower case, other characters as "_" (as licence templates name reports).</summary>
        public static string Key(string? name)
        {
            var key = new System.Text.StringBuilder();
            foreach (var c in (name ?? string.Empty).Trim().ToLowerInvariant())
                key.Append(char.IsLetterOrDigit(c) ? c : '_');
            var text = key.ToString();
            while (text.Contains("__", StringComparison.Ordinal))
                text = text.Replace("__", "_", StringComparison.Ordinal);
            return text.Trim('_');
        }

        private static JsonObject Forms(IEnumerable<PrintedOtherForm> forms, out JsonObject? main)
        {
            var named = new JsonObject();
            main = null;
            foreach (var form in forms)
            {
                var answers = new JsonObject();
                var labels = new JsonObject();
                foreach (var section in form.Sections)
                    Collect(section.Items, answers, labels);
                var names = new JsonObject
                {
                    ["title"] = form.Title,
                    ["kind"] = form.IsReport ? "report" : "application",
                    ["answers"] = answers,
                    ["labels"] = labels,
                    ["data"] = Parse(form.DataJson),
                    ["savedBy"] = form.SavedBy,
                    ["savedOn"] = form.SavedOn == null ? null : Iso(form.SavedOn.Value.ToLocalTime())
                };
                if (!named.ContainsKey(form.FormId))
                    named[form.FormId] = names;
                var key = Key(form.Name);
                if (key.Length > 0 && !named.ContainsKey(key))
                    named[key] = names.DeepClone();
                if (form.IsMainApplicationForm && main == null)
                    main = names.DeepClone().AsObject();
            }
            return named;
        }

        /// <summary>Answers by question name; a panel's questions are named on their own (as in the stored answers) too.</summary>
        private static void Collect(IEnumerable<PrintedItem> items, JsonObject answers, JsonObject labels)
        {
            foreach (var item in items)
            {
                if (item.Kind == PrintedItemKind.Group)
                    Collect(item.Children, answers, labels);
                if (string.IsNullOrEmpty(item.Name) || item.Kind == PrintedItemKind.Note)
                    continue;
                answers[item.Name] = Value(item);
                labels[item.Name] = item.Label;
            }
        }

        private static JsonNode? Value(PrintedItem item) => item.Kind switch
        {
            PrintedItemKind.Answer => item.ImageSrc ?? (item.Files.Count > 0 ? string.Join(", ", item.Files) : item.Text ?? string.Empty),
            PrintedItemKind.Group => Named(item.Children),
            PrintedItemKind.Table => new JsonObject
            {
                ["columns"] = new JsonArray(item.Columns.Select(c => (JsonNode?)c).ToArray()),
                ["rows"] = new JsonArray(item.Rows.Select(r => (JsonNode?)new JsonArray(r.Select(c => (JsonNode?)c).ToArray())).ToArray())
            },
            PrintedItemKind.Repeat => new JsonArray(item.Entries.Select(e => (JsonNode?)Named(e)).ToArray()),
            _ => item.Text
        };

        private static JsonObject Named(IEnumerable<PrintedItem> items)
        {
            var named = new JsonObject();
            Collect(items, named, new JsonObject());
            return named;
        }

        private static JsonArray Items(IEnumerable<PrintedItem> items) =>
            new(items.Select(i => (JsonNode?)new JsonObject
            {
                ["name"] = i.Name,
                ["label"] = i.Label,
                ["kind"] = i.Kind.ToString().ToLowerInvariant(),
                ["text"] = i.Text,
                ["image"] = i.ImageSrc,
                ["files"] = new JsonArray(i.Files.Select(f => (JsonNode?)f).ToArray()),
                ["children"] = Items(i.Children),
                ["columns"] = new JsonArray(i.Columns.Select(c => (JsonNode?)c).ToArray()),
                ["rows"] = new JsonArray(i.Rows.Select(r => (JsonNode?)new JsonArray(r.Select(c => (JsonNode?)c).ToArray())).ToArray()),
                ["entries"] = new JsonArray(i.Entries.Select(e => (JsonNode?)Items(e)).ToArray())
            }).ToArray());

        private static string Iso(DateTime date) => date.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture);

        private static JsonNode? Parse(string? json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return new JsonObject();
            try
            {
                return JsonNode.Parse(json);
            }
            catch (JsonException)
            {
                return new JsonObject();
            }
        }
    }
}
