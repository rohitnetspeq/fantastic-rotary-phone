using ATOGRegistration.Application.DTOs;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ATOGRegistration.Infrastructure.Services.Licensing
{
    /// <summary>
    /// Renewals and change requests that may change only some questions (Admin → Licences): which answers are locked,
    /// and the form with the locked questions read-only. The renewal / change fields set by the system and the uploads of
    /// the application type's documents (doc_…) are never locked.
    /// </summary>
    public static class LicenceFormLocks
    {
        public static IReadOnlySet<string> Fields(string? list) =>
            (list ?? string.Empty).Split(new[] { ',', ';', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .ToHashSet(StringComparer.Ordinal);

        public static bool IsLocked(string name, IReadOnlySet<string> editable) =>
            !editable.Contains(name) && !RenewalFormKeys.All.Contains(name) && !name.StartsWith("doc_", StringComparison.Ordinal);

        /// <summary>
        /// Questions opened by a type of change only: each becomes editable while the type question has one of its
        /// types (SurveyJS enableIf; works for a single choice and a multi-select).
        /// </summary>
        public static void OpenWhen(JsonObject schema, string typeField, IReadOnlyDictionary<string, List<string>> typesByField)
        {
            void Walk(JsonArray? elements)
            {
                if (elements == null)
                    return;
                foreach (var element in elements.OfType<JsonObject>())
                {
                    if (element["type"]?.GetValue<string>() == "panel")
                    {
                        Walk(element["elements"] as JsonArray);
                        continue;
                    }
                    var name = element["name"]?.GetValue<string>();
                    if (name == null || !typesByField.TryGetValue(name, out var types) || types.Count == 0)
                        continue;
                    var quoted = types.Select(t => "'" + t.Replace("'", "\\'") + "'").ToList();
                    element["readOnly"] = false;
                    element["enableIf"] = $"{{{typeField}}} anyof [{string.Join(", ", quoted)}]"
                        + string.Concat(quoted.Select(q => $" or {{{typeField}}} = {q}"));
                }
            }
            if (schema["pages"] is JsonArray pages)
                foreach (var page in pages.OfType<JsonObject>())
                    Walk(page["elements"] as JsonArray);
            Walk(schema["elements"] as JsonArray);
        }

        /// <summary>The type(s) chosen in an answer: a text, or a multi-select's list.</summary>
        public static IReadOnlyList<string> Chosen(object? answer) => answer switch
        {
            null => Array.Empty<string>(),
            JsonElement { ValueKind: JsonValueKind.Array } list => list.EnumerateArray().Select(v => v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : v.ToString()).ToList(),
            JsonElement { ValueKind: JsonValueKind.String } text => new[] { text.GetString() ?? "" },
            JsonElement other => new[] { other.ToString() },
            System.Collections.IEnumerable list and not string => list.Cast<object?>().Select(v => v?.ToString() ?? "").ToList(),
            _ => new[] { answer.ToString() ?? "" }
        };

        /// <summary>Sets every locked question read-only (panels stay open so their editable questions can be changed).</summary>
        public static void Lock(JsonObject schema, IReadOnlySet<string> editable)
        {
            if (schema["pages"] is JsonArray pages)
                foreach (var page in pages.OfType<JsonObject>())
                    Lock(page["elements"] as JsonArray, editable);
            Lock(schema["elements"] as JsonArray, editable);
        }

        private static void Lock(JsonArray? elements, IReadOnlySet<string> editable)
        {
            if (elements == null)
                return;
            foreach (var element in elements.OfType<JsonObject>())
            {
                var type = element["type"]?.GetValue<string>();
                if (type == "panel")
                {
                    Lock(element["elements"] as JsonArray, editable);
                    continue;
                }
                var name = element["name"]?.GetValue<string>();
                if (type is "html" or "image" || string.IsNullOrEmpty(name) || !IsLocked(name, editable))
                    continue;
                element["readOnly"] = true;
            }
        }
    }
}
