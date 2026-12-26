using System.Text.Json.Serialization;

namespace ATOGRegistration.DynamicDashboard.Contracts.DTOs.DynamicReport
{
	public class AggregationConfiguration
	{
		[JsonPropertyName("aggregations")]
		public List<ReportAggregationItem> Aggregations { get; set; } = [];
	}

	public class ReportAggregationItem
	{
		// Stable identifier referenced by summary cards or chart widgets.
		[JsonPropertyName("key")]
		public string Key { get; set; } = default!;

		// Field from the provider's dataset (null/empty when Function == "Formula").
		[JsonPropertyName("field")]
		public string? Field { get; set; }

		// For example: Count, Sum, Average, Min, Max, DistinctCount, or Formula.
		[JsonPropertyName("function")]
		public string Function { get; set; } = default!;

		[JsonPropertyName("label")]
		public string? Label { get; set; }

		// Optional: When provided, groups results by these fields instead of returning a single scalar.
		[JsonPropertyName("groupBy")]
		public List<string>? GroupBy { get; set; }

		// Optional: Sort direction for grouped results ("asc" or "desc"). Defaults to descending by metric value.
		[JsonPropertyName("sortDirection")]
		public string? SortDirection { get; set; }

		// Optional: Limit number of buckets returned (e.g., Top 10 districts).
		[JsonPropertyName("top")]
		public int? Top { get; set; }

		// Optional: Post-aggregation KPI formula referencing other scalar aggregation keys, e.g. "([ApprovedCount] / NULLIF([TotalApps], 0)) * 100".
		[JsonPropertyName("formula")]
		public string? Formula { get; set; }

		// Optional: Display format hint for summary cards/charts (e.g., "0.00%", "#,##0.00").
		[JsonPropertyName("formatString")]
		public string? FormatString { get; set; }
	}
}
