using ATOGRegistration.Application.DTOs;
using QRCoder;
using System.Globalization;
using System.Text.Json;

namespace ATOGRegistration.Web.Models.Certificates
{
    /// <summary>
    /// The model of every licence / certificate partial view (Admin → Licences → Document view), the same for all
    /// services: the licence, the details fixed when it was recorded, and helpers to print them. A service's view picks
    /// what it prints, e.g. <c>@Model.Answer("tradeName")</c>, <c>@Model.Label("district")</c>, <c>@Model.Rows("partners")</c>,
    /// <c>@Model.Approval("Approve")</c>.
    /// </summary>
    public sealed class LicenceDocumentModel
    {
        private static readonly CultureInfo India = CultureInfo.GetCultureInfo("en-IN");
        private readonly JsonElement _snapshot;

        public LicenceDocumentModel(LicenceDocumentDto licence, string verifyUrl, bool forPdf)
        {
            Licence = licence;
            VerifyUrl = verifyUrl;
            ForPdf = forPdf;
            try
            {
                _snapshot = JsonDocument.Parse(string.IsNullOrWhiteSpace(licence.SnapshotJson) ? "{}" : licence.SnapshotJson).RootElement.Clone();
            }
            catch (JsonException)
            {
                _snapshot = JsonDocument.Parse("{}").RootElement.Clone();
            }
        }

        public LicenceDocumentDto Licence { get; }

        /// <summary>The public page that confirms the document (also in the QR code).</summary>
        public string VerifyUrl { get; }

        /// <summary>Rendered for the PDF (no toolbar); otherwise the printable page.</summary>
        public bool ForPdf { get; }

        /// <summary>A designed template, rendered and made safe (DocumentTemplateHtml), printed instead of a view; and its styles.</summary>
        public string? TemplateHtml { get; set; }
        public string? TemplateCss { get; set; }

        /// <summary>The PDF of this licence or document (toolbar).</summary>
        public string DownloadPath => Licence.DocumentId is { } id ? $"/Certificates/DownloadDocument/{id}" : $"/Certificates/Download/{Licence.LicenceId}";

        public string? ApplicationNumber => Text(_snapshot, "applicationNumber") ?? Licence.SubjectNumber;
        public string? ApplicantName => Text(_snapshot, "applicantName");
        public DateTime? SubmittedOn => Date(_snapshot, "submittedOn");

        /// <summary>
        /// A form answer as text: "tradeName", "data.tradeName" or a path into a panel ("address.district"). Choice
        /// answers print their text when the form stored it; lists are joined with commas. Null when not answered.
        /// </summary>
        public string? Answer(string path) => Find(path) is { } value ? AsText(value) : null;

        /// <summary>Like <see cref="Answer"/>, with <paramref name="fallback"/> when not answered.</summary>
        public string AnswerOr(string path, string fallback = "—") => Answer(path) is { Length: > 0 } text ? text : fallback;

        /// <summary>
        /// A choice answer's text as the form showed it (dropdown, master list, Yes/No labels; snapshot "labels"):
        /// "district", or in a row "plots.0.landType" (rows counted from 0). The answer itself when no text was kept.
        /// </summary>
        public string? Label(string path) =>
            Find("labels", path) is { ValueKind: JsonValueKind.String } label && label.GetString() is { Length: > 0 } text ? text : Answer(path);

        /// <summary>Like <see cref="Label"/>, with <paramref name="fallback"/> when not answered.</summary>
        public string LabelOr(string path, string fallback = "—") => Label(path) is { Length: > 0 } text ? text : fallback;

        /// <summary>The rows of a list question (dynamic panel / matrix), each readable with <see cref="Cell"/>.</summary>
        public IReadOnlyList<JsonElement> Rows(string path) =>
            Find(path) is { ValueKind: JsonValueKind.Array } rows ? rows.EnumerateArray().ToList() : Array.Empty<JsonElement>();

        /// <summary>A value of one row of <see cref="Rows"/>.</summary>
        public static string? Cell(JsonElement row, string name) =>
            row.ValueKind == JsonValueKind.Object && row.TryGetProperty(name, out var value) ? AsText(value) : null;

        /// <summary>The officers' actions in order: action, by, on, remarks.</summary>
        public IReadOnlyList<(string Action, string By, DateTime? On, string? Remarks)> Approvals =>
            Items("approvals").Select(a => (Text(a, "action") ?? string.Empty, Text(a, "by") ?? string.Empty, Date(a, "on"), Text(a, "remarks"))).ToList();

        /// <summary>The last time an action with this label (e.g. "Approve") was taken: who and when.</summary>
        public (string By, DateTime? On)? Approval(string actionLabel) =>
            Approvals.LastOrDefault(a => string.Equals(a.Action, actionLabel, StringComparison.OrdinalIgnoreCase)) is { Action.Length: > 0 } found
                ? (found.By, found.On) : null;

        /// <summary>Fees paid: purpose, amount, paid on, how, reference.</summary>
        public IReadOnlyList<(string Purpose, decimal Amount, DateTime? PaidOn, string? Mode, string? Reference)> Fees =>
            Items("fees").Select(f => (Text(f, "purpose") ?? string.Empty,
                f.TryGetProperty("amount", out var amount) && amount.TryGetDecimal(out var value) ? value : 0m,
                Date(f, "paidOn"), Text(f, "mode"), Text(f, "reference"))).ToList();

        public static string Money(decimal amount) => "₹" + amount.ToString("#,##0.00", India);
        public static string Day(DateTime? date) => date?.ToString("dd MMM yyyy", India) ?? "—";
        public static string Day(DateTime date) => date.ToString("dd MMM yyyy", India);

        /// <summary>The QR code of <see cref="VerifyUrl"/> as an image address (data URI) for an &lt;img&gt;.</summary>
        public string QrImage(int pixelsPerModule = 4)
        {
            using var generator = new QRCodeGenerator();
            using var data = generator.CreateQrCode(VerifyUrl, QRCodeGenerator.ECCLevel.M);
            var png = new PngByteQRCode(data).GetGraphic(pixelsPerModule);
            return "data:image/png;base64," + Convert.ToBase64String(png);
        }

        // ------------------------------------------------------------------ reading the snapshot

        /// <summary>A path into the answers ("data") or their texts ("labels"); a number picks a row of a list.</summary>
        private JsonElement? Find(string path) => Find("data", path);

        private JsonElement? Find(string root, string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !_snapshot.TryGetProperty(root, out var current))
                return null;
            var parts = path.Trim().Split('.', StringSplitOptions.RemoveEmptyEntries);
            foreach (var part in parts.SkipWhile((p, i) => i == 0 && p == "data"))
            {
                if (current.ValueKind == JsonValueKind.Array && int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var index))
                {
                    if (index >= current.GetArrayLength())
                        return null;
                    current = current[index];
                }
                else if (current.ValueKind != JsonValueKind.Object || !current.TryGetProperty(part, out current))
                    return null;
            }
            return current;
        }

        private IEnumerable<JsonElement> Items(string name) =>
            _snapshot.TryGetProperty(name, out var items) && items.ValueKind == JsonValueKind.Array ? items.EnumerateArray() : Enumerable.Empty<JsonElement>();

        private static string? Text(JsonElement element, string name) =>
            element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) ? AsText(value) : null;

        private static DateTime? Date(JsonElement element, string name) =>
            Text(element, name) is { } text && DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var date)
                ? date.Kind == DateTimeKind.Utc ? date.ToLocalTime() : date
                : null;

        private static string? AsText(JsonElement value) => value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.GetRawText(),
            JsonValueKind.True => "Yes",
            JsonValueKind.False => "No",
            JsonValueKind.Array => string.Join(", ", value.EnumerateArray().Select(AsText).Where(t => !string.IsNullOrEmpty(t))),
            // A choice stored as { value, text }: its text
            JsonValueKind.Object => value.TryGetProperty("text", out var text) ? AsText(text)
                : value.TryGetProperty("name", out var name) ? AsText(name) : null,
            _ => null
        };
    }
}
