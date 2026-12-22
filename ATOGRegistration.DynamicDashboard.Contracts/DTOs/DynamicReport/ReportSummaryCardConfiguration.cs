using System.Text.Json.Serialization;


namespace ATOGRegistration.DynamicDashboard.Contracts.DTOs.DynamicReport
{
    public class ReportSummaryConfiguration
    {
        [JsonPropertyName("cards")]
        public List<ReportSummaryCardConfiguration> Cards { get; set; } = [];
    }

    public class ReportSummaryCardConfiguration
    {
        [JsonPropertyName("key")]
        public string Key { get; set; } = default!;

        [JsonPropertyName("title")]
        public string Title { get; set; } = default!;

        [JsonPropertyName("subtitle")]
        public string SubTitle { get; set; } = default!;

        [JsonPropertyName("aggregationKey")]
        public string AggregationKey { get; set; } = default!;

        [JsonPropertyName("visualizationType")]
        public string VisualizationType { get; set; } = "Metric";

        // Legacy properties retained for backward compatibility.
        [JsonPropertyName("format")]
        public string? Format { get; set; }

        [JsonPropertyName("prefix")]
        public string? Prefix { get; set; }

        [JsonPropertyName("suffix")]
        public string? Suffix { get; set; }
    }
}
