using Microsoft.EntityFrameworkCore;
using ATOGRegistration.Workflow.Data;
using ATOGRegistration.Workflow.Interfaces.Adapters;
using ATOGRegistration.Workflow.Models.Constants;
using ATOGRegistration.Workflow.Models.Dtos.Adapters;
using ATOGRegistration.Workflow.Models.Dtos.Graph;
using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using ATOGRegistration.Workflow.Models.Entities;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ATOGRegistration.Workflow.Services
{
    /// <summary>
    /// The documents a step checks (ReviewParams.DocumentChecks): the uploads of the application (the form's file
    /// questions, or the steps' own list) with this step's latest check of each, counted only while the file is the
    /// one checked, and other steps' checks of the same file for reference.
    /// </summary>
    internal static class WorkflowDocumentChecks
    {
        public static async Task<List<DocumentCheckItemDto>> ListAsync(WorkflowDbContext db, IWorkflowFormCatalog forms, utblWfInstance instance,
            string? dataJson, CompiledWorkflow workflow, WorkflowNode node, DocumentCheckParams settings, CancellationToken cancellationToken)
        {
            var formId = await db.utblWfServices.AsNoTracking().Where(s => s.Id == instance.ServiceId).Select(s => s.FormId).FirstOrDefaultAsync(cancellationToken);
            IReadOnlyList<FormFieldInfo> fields = string.IsNullOrEmpty(formId) ? Array.Empty<FormFieldInfo>() : await forms.GetFieldsAsync(formId, cancellationToken);
            var titles = fields.GroupBy(f => f.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First().Title, StringComparer.OrdinalIgnoreCase);

            var answers = Answers(dataJson);
            var names = settings.Fields.Count > 0
                ? settings.Fields
                : fields.Where(f => string.Equals(f.Type, "file", StringComparison.OrdinalIgnoreCase)).Select(f => f.Name)
                    .Concat(answers.Where(a => LooksLikeUpload(a.Value)).Select(a => a.Key))
                    .Distinct(StringComparer.OrdinalIgnoreCase).ToList();

            var rows = await db.utblWfDocumentChecks.AsNoTracking()
                .Where(c => c.InstanceId == instance.Id && c.ClearedOn == null)
                .OrderByDescending(c => c.Id)
                .ToListAsync(cancellationToken);
            var statuses = settings.StatusesOrDefault;

            var result = new List<DocumentCheckItemDto>();
            foreach (var name in names)
            {
                if (!answers.TryGetValue(name, out var value) || !Answered(value))
                    continue; // not uploaded (e.g. a document not asked of this applicant)

                var fingerprint = Fingerprint(value);
                var item = new DocumentCheckItemDto
                {
                    Field = name,
                    Title = titles.TryGetValue(name, out var title) && !string.IsNullOrWhiteSpace(title) ? title : Humanize(name),
                    ValueJson = value.GetRawText()
                };

                var mine = rows.FirstOrDefault(r => r.NodeId == node.Id && string.Equals(r.FieldName, name, StringComparison.OrdinalIgnoreCase));
                if (mine?.Status != null)
                {
                    if (mine.Fingerprint == fingerprint)
                    {
                        item.Status = mine.Status;
                        item.StatusLabel = statuses.FirstOrDefault(s => s.Key == mine.Status)?.Label ?? mine.Status;
                        item.Ok = mine.IsOk;
                        item.Remarks = mine.Remarks;
                        item.CheckedBy = mine.CheckedByName;
                        item.CheckedOn = mine.CheckedOn;
                    }
                    else
                        item.Changed = true;
                }

                foreach (var other in rows.Where(r => r.NodeId != node.Id && r.Fingerprint == fingerprint && r.Status != null
                        && string.Equals(r.FieldName, name, StringComparison.OrdinalIgnoreCase))
                    .GroupBy(r => r.NodeId).Select(g => g.First()))
                {
                    var step = workflow.FindNode(other.NodeId);
                    var stepStatuses = step == null ? DocumentCheckParams.DefaultStatuses
                        : WorkflowJson.ReadParams<ReviewParams>(step.Params).DocumentChecks?.StatusesOrDefault ?? DocumentCheckParams.DefaultStatuses;
                    item.OtherSteps.Add(new DocumentCheckNoteDto
                    {
                        StepName = step?.Name ?? other.NodeId,
                        StatusLabel = stepStatuses.FirstOrDefault(s => s.Key == other.Status)?.Label ?? other.Status,
                        Ok = other.IsOk,
                        Remarks = other.Remarks,
                        CheckedBy = other.CheckedByName,
                        CheckedOn = other.CheckedOn
                    });
                }
                result.Add(item);
            }
            return result;
        }

        /// <summary>Why a button that needs every document verified is not available yet; null when all are.</summary>
        public static string? NotVerified(IReadOnlyList<DocumentCheckItemDto> documents)
        {
            if (documents.Count == 0)
                return null;
            var open = documents.Where(d => !d.Ok).Select(d => d.Title).ToList();
            return open.Count == 0 ? null
                : $"Verify every document first ({documents.Count - open.Count} of {documents.Count} verified). Still to verify: {string.Join(", ", open)}.";
        }

        /// <summary>
        /// The documents marked with a problem, as remarks lines: "• Age proof: Not clear – blurred"; the "other" status
        /// with remarks (the panel's "Request re-upload") reads "• Age proof: blurred".
        /// </summary>
        public static string ProblemLines(IEnumerable<DocumentCheckItemDto> problems) =>
            string.Join("\n", problems.Select(d => string.IsNullOrWhiteSpace(d.Remarks)
                ? $"• {d.Title}: {d.StatusLabel}"
                : d.Status == "other" ? $"• {d.Title}: {d.Remarks}" : $"• {d.Title}: {d.StatusLabel} – {d.Remarks}"));

        public static string Fingerprint(JsonElement value) =>
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value.GetRawText())))[..32];

        public static Dictionary<string, JsonElement> Answers(string? dataJson)
        {
            var answers = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(dataJson))
                return answers;
            try
            {
                using var document = JsonDocument.Parse(dataJson);
                if (document.RootElement.ValueKind != JsonValueKind.Object)
                    return answers;
                foreach (var property in document.RootElement.EnumerateObject())
                    answers[property.Name] = property.Value.Clone();
            }
            catch (JsonException)
            {
            }
            return answers;
        }

        private static bool Answered(JsonElement value) => value.ValueKind switch
        {
            JsonValueKind.Null or JsonValueKind.Undefined => false,
            JsonValueKind.String => !string.IsNullOrWhiteSpace(value.GetString()),
            JsonValueKind.Array => value.GetArrayLength() > 0,
            _ => true
        };

        /// <summary>A SurveyJS upload: a list of { name, type, content }.</summary>
        private static bool LooksLikeUpload(JsonElement value) =>
            value.ValueKind == JsonValueKind.Array && value.GetArrayLength() > 0
            && value.EnumerateArray().All(e => e.ValueKind == JsonValueKind.Object && e.TryGetProperty("content", out _) && e.TryGetProperty("name", out _));

        /// <summary>doc_landRecord → Land record; ageProof → Age proof.</summary>
        private static string Humanize(string name)
        {
            var text = name.StartsWith("doc_", StringComparison.OrdinalIgnoreCase) ? name[4..] : name;
            var builder = new StringBuilder();
            foreach (var c in text.Replace('_', ' '))
            {
                if (char.IsUpper(c) && builder.Length > 0 && builder[^1] != ' ')
                    builder.Append(' ');
                builder.Append(builder.Length == 0 ? char.ToUpperInvariant(c) : char.ToLowerInvariant(c));
            }
            return builder.ToString();
        }
    }
}
