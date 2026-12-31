using ATOGRegistration.Licensing.Models.Dtos;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ATOGRegistration.Licensing.Services
{
    /// <summary>The licence or document a template prints (its number, title, dates, state).</summary>
    public sealed record DocumentHeader(string? Number, string Name, DateTime IssuedOn, DateTime ValidFrom, DateTime? ValidTo, string Status, bool IsValid, int Version = 1,
        string? EarlierNumber = null, JsonObject? Values = null);

    /// <summary>
    /// What templates and answer conditions read, built from the snapshot fixed at issue (LicenceSnapshotBuilder):
    /// <list type="bullet">
    /// <item><c>data.*</c>: the form's answers (rows of lists as arrays);</item>
    /// <item><c>reports.&lt;report&gt;.*</c>: the latest answers of each officer report form, by the form's name in
    /// lower case with _ for spaces (e.g. reports.valuation_report.total) or by its id;</item>
    /// <item><c>application.number / type / submitted_on / applicant_name</c>;</item>
    /// <item><c>approvals</c> (step, action, by, on, remarks), <c>last_approval</c>; <c>final_approval</c> (the same, of
    /// who approved it finally, with <c>signature</c> and <c>stamp</c>: their images, for &lt;img src&gt;); <c>fees</c> (purpose, amount,
    /// paid_on, mode, reference, challan), <c>fees_total</c>;</item>
    /// <item><c>licence.*</c> and <c>document.*</c>: number, name, issued_on, valid_from, valid_to, status, valid, version,
    /// earlier_number, values.&lt;key&gt; (carried values);</item>
    /// <item><c>qr_image</c> (for &lt;img src&gt;), <c>verify_url</c>, <c>today</c>.</item>
    /// </list>
    /// </summary>
    public static class DocumentModel
    {
        /// <summary>
        /// Where an answer's text is kept beside it (snapshot "labels", see the label filter): each object of answers,
        /// also a row of a list, holds its questions' texts under this name.
        /// </summary>
        public const string LabelsKey = "__labels";

        /// <summary>Filled in by the host when it shows the page: the QR code image and the verification address.</summary>
        public const string QrPlaceholder = "__DOC_QR__";
        public const string VerifyUrlPlaceholder = "__DOC_VERIFY_URL__";

        public static JsonObject Build(string? snapshotJson, DocumentHeader? licence, DocumentHeader? document)
        {
            var snapshot = Parse(snapshotJson);
            var data = Copy(snapshot["data"]) ?? new JsonObject();
            AttachLabels(data, snapshot["labels"]);
            var model = new JsonObject
            {
                ["data"] = data,
                ["application"] = new JsonObject
                {
                    ["number"] = Copy(snapshot["applicationNumber"]),
                    ["type"] = Copy(snapshot["applicationType"]),
                    ["submitted_on"] = Copy(snapshot["submittedOn"]),
                    ["applicant_name"] = Copy(snapshot["applicantName"])
                },
                ["applicant_name"] = Copy(snapshot["applicantName"]),
                ["qr_image"] = QrPlaceholder,
                ["verify_url"] = VerifyUrlPlaceholder,
                ["today"] = DateTime.Today.ToString("yyyy-MM-dd")
            };

            // Officer reports, by form id and by name
            var reports = new JsonObject();
            var titles = snapshot["reportTitles"] as JsonObject;
            var reportLabels = snapshot["reportLabels"] as JsonObject;
            if (snapshot["reports"] is JsonObject saved)
            {
                foreach (var (formId, answers) in saved)
                {
                    var labelled = Copy(answers);
                    AttachLabels(labelled, reportLabels?[formId]);
                    reports[formId] = labelled;
                    var alias = Slug(titles?[formId]?.GetValue<string>());
                    if (alias.Length > 0 && !saved.ContainsKey(alias) && !reports.ContainsKey(alias))
                        reports[alias] = Copy(labelled);
                }
            }
            model["reports"] = reports;

            var approvals = new JsonArray();
            foreach (var approval in (snapshot["approvals"] as JsonArray ?? new JsonArray()).OfType<JsonObject>())
                approvals.Add(Approval(approval));
            model["last_approval"] = approvals.Count > 0 ? Copy(approvals[^1]) : null;
            model["approvals"] = approvals;
            model["final_approval"] = snapshot["finalApproval"] is JsonObject final ? Approval(final) : null;

            var fees = new JsonArray();
            var total = 0m;
            foreach (var fee in (snapshot["fees"] as JsonArray ?? new JsonArray()).OfType<JsonObject>())
            {
                var amount = DocumentTemplateEngine.Values.Number(fee["amount"]) ?? 0m;
                total += amount;
                fees.Add(new JsonObject
                {
                    ["purpose"] = Copy(fee["purpose"]),
                    ["amount"] = amount,
                    ["paid_on"] = Copy(fee["paidOn"]),
                    ["mode"] = Copy(fee["mode"]),
                    ["reference"] = Copy(fee["reference"]),
                    ["challan"] = Copy(fee["challan"])
                });
            }
            model["fees"] = fees;
            model["fees_total"] = total;

            model["licence"] = Header(licence ?? document);
            model["document"] = Header(document ?? licence);
            return model;
        }

        /// <summary>Who approved a snapshot's application finally, and when (UTC); null when not known (an older snapshot).</summary>
        public static (string UserId, DateTime On)? FinalApprover(string? snapshotJson) =>
            Parse(snapshotJson)["finalApproval"] is JsonObject final
                && final["byId"] is JsonValue id && id.TryGetValue<string>(out var userId) && userId.Length > 0
                && final["on"] is JsonValue on && on.TryGetValue<DateTime>(out var date)
                ? (userId, date.Kind == DateTimeKind.Local ? date.ToUniversalTime() : date) : null;

        /// <summary>Puts the final approver's images (data URIs; null: none) into the model.</summary>
        public static void SetSignature(JsonObject model, string? signature, string? stamp)
        {
            if (signature == null && stamp == null)
                return;
            if (model["final_approval"] is not JsonObject final)
                model["final_approval"] = final = new JsonObject();
            final["signature"] = signature;
            final["stamp"] = stamp;
        }

        private static JsonObject Approval(JsonObject approval) => new()
        {
            ["step"] = Copy(approval["step"]),
            ["action"] = Copy(approval["action"]),
            ["by"] = Copy(approval["by"]),
            ["on"] = Copy(approval["on"]),
            ["remarks"] = Copy(approval["remarks"])
        };

        /// <summary>A rule's field, from the model: "data.x", "reports.r.x", "application.type"; a bare name is a form answer.</summary>
        public static object? Resolve(JsonObject model, string field)
        {
            var parts = (field ?? string.Empty).Trim().Split('.', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length == 0)
                return null;
            object? current = model.ContainsKey(parts[0]) ? model : model["data"];
            foreach (var part in parts)
                current = DocumentTemplateEngine.Values.Get(current, part);
            return current;
        }

        public static bool Holds(DocumentRule? rule, JsonObject model)
        {
            if (rule == null || string.IsNullOrWhiteSpace(rule.Field))
                return true;
            var value = Resolve(model, rule.Field);
            var values = rule.Values.Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v.Trim()).ToList();
            var holds = values.Count == 0
                ? DocumentTemplateEngine.Values.Truthy(value)
                : DocumentTemplateEngine.Values.Items(value).Any(item => values.Any(v => DocumentTemplateEngine.Values.Same(item, v)));
            return rule.Not ? !holds : holds;
        }

        /// <summary>The first variant whose condition holds, or null.</summary>
        public static DocumentVariant? Choose(IEnumerable<DocumentVariant>? variants, JsonObject model) =>
            variants?.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v.Field) && Holds(v, model));

        /// <summary>"Valuation Report (HS)" → "valuation_report_hs".</summary>
        public static string Slug(string? title)
        {
            var slug = new StringBuilder();
            foreach (var c in (title ?? string.Empty).Trim().ToLowerInvariant())
                slug.Append(char.IsLetterOrDigit(c) ? c : '_');
            var text = slug.ToString();
            while (text.Contains("__", StringComparison.Ordinal))
                text = text.Replace("__", "_", StringComparison.Ordinal);
            return text.Trim('_');
        }

        private static JsonObject? Header(DocumentHeader? header) => header == null ? null : new JsonObject
        {
            ["number"] = header.Number,
            ["name"] = header.Name,
            ["issued_on"] = header.IssuedOn.ToString("yyyy-MM-ddTHH:mm:ss"),
            ["valid_from"] = header.ValidFrom.ToString("yyyy-MM-dd"),
            ["valid_to"] = header.ValidTo?.ToString("yyyy-MM-dd"),
            ["status"] = header.Status,
            ["valid"] = header.IsValid,
            ["version"] = header.Version,
            ["earlier_number"] = header.EarlierNumber,
            ["values"] = header.Values?.DeepClone() ?? new JsonObject()
        };

        /// <summary>Puts each object's texts beside its answers, down into rows (dynamic panels, matrices).</summary>
        private static void AttachLabels(JsonNode? answers, JsonNode? labels)
        {
            switch (answers, labels)
            {
                case (JsonObject obj, JsonObject texts):
                    obj[LabelsKey] = texts.DeepClone();
                    foreach (var (key, nested) in texts)
                        if (nested is JsonObject or JsonArray && obj[key] is { } inner)
                            AttachLabels(inner, nested);
                    break;
                case (JsonArray rows, JsonArray rowTexts):
                    for (var i = 0; i < rows.Count && i < rowTexts.Count; i++)
                        AttachLabels(rows[i], rowTexts[i]);
                    break;
            }
        }

        private static JsonNode? Copy(JsonNode? node) => node?.DeepClone();

        private static JsonObject Parse(string? json)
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
