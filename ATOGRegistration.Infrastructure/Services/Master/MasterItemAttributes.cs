using System.Text.Json;
using System.Text.Json.Nodes;

namespace ATOGRegistration.Infrastructure.Services.Master
{
    /// <summary>A master item's extra fields (utblMstListItem.AttributesJson): a JSON object.</summary>
    public static class MasterItemAttributes
    {
        /// <summary>The fields as compact JSON (null when empty), or an error when it is not a JSON object.</summary>
        public static string? Normalize(string? json, out string? error)
        {
            error = null;
            if (string.IsNullOrWhiteSpace(json))
                return null;
            try
            {
                if (JsonNode.Parse(json) is not JsonObject fields)
                {
                    error = "The extra fields must be a JSON object, e.g. {\"asksHotel\": true}.";
                    return null;
                }
                return fields.Count == 0 ? null : fields.ToJsonString();
            }
            catch (JsonException ex)
            {
                error = "The extra fields are not valid JSON: " + ex.Message;
                return null;
            }
        }

        public static JsonObject Parse(string? json)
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
