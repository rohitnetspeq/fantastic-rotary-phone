using System.Text.Json;
using System.Text.Json.Serialization;

namespace ATOGRegistration.Workflow.Services
{
    /// <summary>Shared JSON settings for definitions and state: camelCase, case-insensitive, enums as names.</summary>
    public static class WorkflowJson
    {
        public static readonly JsonSerializerOptions Options = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            Converters = { new JsonStringEnumConverter() }
        };

        public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Options);

        public static T? Deserialize<T>(string? json) =>
            string.IsNullOrWhiteSpace(json) ? default : JsonSerializer.Deserialize<T>(json, Options);

        /// <summary>Reads a node's Params into its typed settings class (defaults when absent).</summary>
        public static T ReadParams<T>(JsonElement? element) where T : new()
        {
            if (element == null || element.Value.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
                return new T();

            return element.Value.Deserialize<T>(Options) ?? new T();
        }
    }
}
