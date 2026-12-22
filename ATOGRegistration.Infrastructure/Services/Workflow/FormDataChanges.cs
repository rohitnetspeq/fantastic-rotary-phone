using ATOGRegistration.Workflow.Models.Dtos.Runtime;
using System.Text.Json.Nodes;

namespace ATOGRegistration.Infrastructure.Services.Workflow
{
    /// <summary>
    /// The answers that differ between two saves of an application form (SurveyJS data, one property per question),
    /// as short text for the workflow history. Empty values (null, "", [], {}) count as the same.
    /// </summary>
    public static class FormDataChanges
    {
        public static List<FieldChange> Compare(string? oldJson, string? newJson)
        {
            var before = Parse(oldJson);
            var after = Parse(newJson);
            var changes = new List<FieldChange>();

            // In the order of the new data, then answers that were removed
            foreach (var name in after.Select(p => p.Key).Concat(before.Select(p => p.Key)).Distinct())
            {
                var oldValue = before[name];
                var newValue = after[name];
                if (IsEmpty(oldValue) && IsEmpty(newValue) || JsonNode.DeepEquals(oldValue, newValue))
                    continue;
                changes.Add(new FieldChange { Field = name, Old = Describe(oldValue), New = Describe(newValue) });
            }
            return changes;
        }

        private static JsonObject Parse(string? json)
        {
            if (string.IsNullOrWhiteSpace(json))
                return new JsonObject();
            try
            {
                return JsonNode.Parse(json) as JsonObject ?? new JsonObject();
            }
            catch (System.Text.Json.JsonException)
            {
                return new JsonObject();
            }
        }

        private static bool IsEmpty(JsonNode? node) => node switch
        {
            null => true,
            JsonArray array => array.Count == 0,
            JsonObject obj => obj.Count == 0,
            JsonValue value => value.TryGetValue<string>(out var text) && string.IsNullOrWhiteSpace(text),
            _ => false
        };

        /// <summary>Text for a value: files by their names, lists joined, anything else as JSON.</summary>
        private static string? Describe(JsonNode? node)
        {
            if (IsEmpty(node))
                return null;
            if (node is JsonValue value)
                return value.TryGetValue<string>(out var text) ? text : value.ToJsonString();
            if (node is JsonArray array)
            {
                // Uploaded files: [{ name, type, content }]
                if (array.All(i => i is JsonObject o && o["name"] is JsonValue))
                    return string.Join(", ", array.Select(i => i!["name"]!.GetValue<string>()));
                if (array.All(i => i is JsonValue))
                    return string.Join(", ", array.Select(i => Describe(i)));
            }
            return node!.ToJsonString();
        }
    }
}
