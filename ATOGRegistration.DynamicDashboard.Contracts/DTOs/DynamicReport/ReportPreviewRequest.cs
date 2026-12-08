using System.Text.Json.Serialization;
using ATOGRegistration.DynamicDashboard.Contracts.ViewModels.Report;

namespace ATOGRegistration.DynamicDashboard.Contracts.DTOs.DynamicReport
{
    public sealed class ReportPreviewRequest
    {
        [JsonPropertyName("datasetDefinitionID")]
        public long DatasetDefinitionID { get; set; }

        [JsonPropertyName("reportKey")]
        public string? ReportKey { get; set; }

        [JsonPropertyName("reportName")]
        public string? ReportName { get; set; }

        [JsonPropertyName("tableConfiguration")]
        public ReportTableConfiguration TableConfiguration { get; set; } = new();

        [JsonPropertyName("aggregationConfiguration")]
        public AggregationConfiguration? AggregationConfiguration { get; set; }

        [JsonPropertyName("summaryConfiguration")]
        public ReportSummaryConfiguration? SummaryConfiguration { get; set; }

        [JsonPropertyName("query")]
        public MatrixQueryOptions? Query { get; set; }

        [JsonPropertyName("filters")]
        public Dictionary<string, object?>? Filters { get; set; }

        [JsonPropertyName("drillThroughFilters")]
        public Dictionary<string, object?>? DrillThroughFilters { get; set; }

        [JsonPropertyName("drillThroughDateGrains")]
        public Dictionary<string, string>? DrillThroughDateGrains { get; set; }
    }
}