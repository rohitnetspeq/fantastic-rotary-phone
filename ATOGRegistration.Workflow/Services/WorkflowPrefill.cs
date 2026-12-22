using ATOGRegistration.Workflow.Models.Dtos.Adapters;
using ATOGRegistration.Workflow.Models.Dtos.Graph;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ATOGRegistration.Workflow.Services
{
    /// <summary>
    /// An officer report form started from the application's answers ("Start from the application's answers"): every
    /// question with the same name is copied (a list with all its rows), then each mapping copies an application answer
    /// into a report question of another name; a list mapping builds one report row per application row, copying the
    /// cells with the same names and the mapped columns.
    /// </summary>
    public static class WorkflowPrefill
    {
        /// <summary>The report's starting answers as JSON, or null when nothing is copied.</summary>
        public static string? Build(string? applicationDataJson, IReadOnlyList<FormFieldInfo> reportFields, IReadOnlyList<PrefillMapping>? mappings)
        {
            if (string.IsNullOrWhiteSpace(applicationDataJson))
                return null;
            JsonObject data;
            try
            {
                if (JsonNode.Parse(applicationDataJson) is not JsonObject parsed)
                    return null;
                data = parsed;
            }
            catch (JsonException)
            {
                return null;
            }

            var fields = reportFields.GroupBy(f => f.Name, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
            var answers = new JsonObject();

            // Same names
            foreach (var (name, value) in data)
            {
                if (fields.ContainsKey(name) && value != null)
                    answers[name] = value.DeepClone();
            }

            // Mapped (they win over a same-name copy)
            foreach (var mapping in mappings ?? Array.Empty<PrefillMapping>())
            {
                var target = mapping.Field?.Trim() ?? string.Empty;
                if (!fields.TryGetValue(target, out var field) || Find(data, mapping.Source) is not { } value)
                    continue;
                answers[target] = mapping.Columns.Count > 0 && value is JsonArray rows
                    ? Rows(rows, field, mapping.Columns)
                    : value.DeepClone();
            }

            return answers.Count == 0 ? null : answers.ToJsonString();
        }

        /// <summary>One report row per application row: cells with the report's column names, then the mapped columns.</summary>
        private static JsonArray Rows(JsonArray rows, FormFieldInfo field, List<PrefillMapping> columns)
        {
            var names = field.Columns.Select(c => c.Name).ToHashSet(StringComparer.Ordinal);
            var result = new JsonArray();
            foreach (var row in rows.OfType<JsonObject>())
            {
                var copy = new JsonObject();
                foreach (var (name, value) in row)
                {
                    if (value != null && (names.Count == 0 || names.Contains(name)))
                        copy[name] = value.DeepClone();
                }
                foreach (var column in columns)
                {
                    var target = column.Field?.Trim() ?? string.Empty;
                    if (target.Length > 0 && Find(row, column.Source) is { } value)
                        copy[target] = value.DeepClone();
                }
                result.Add(copy);
            }
            return result;
        }

        /// <summary>An answer by name, or by a dotted path into a group of answers (e.g. address.pin).</summary>
        private static JsonNode? Find(JsonObject data, string? path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return null;
            var trimmed = path.Trim();
            if (trimmed.StartsWith("data.", StringComparison.Ordinal))
                trimmed = trimmed[5..];
            if (data.TryGetPropertyValue(trimmed, out var direct))
                return direct;
            JsonNode? node = data;
            foreach (var part in trimmed.Split('.'))
            {
                if (node is not JsonObject current || !current.TryGetPropertyValue(part, out node))
                    return null;
            }
            return node;
        }
    }
}
