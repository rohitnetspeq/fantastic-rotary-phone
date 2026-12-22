using ATOGRegistration.DynamicDashboard.Contracts.DTOs.DynamicReport;

namespace ATOGRegistration.DynamicDashboard.Contracts.ViewModels.Report
{
	public class MatrixExecutionRequest
	{
		public MatrixQueryOptions? Query { get; set; }
		public Dictionary<string, object?>? Filters { get; set; }
		public AggregationConfiguration? AggregationConfiguration { get; set; }
		public Dictionary<string, object?>? DrillThroughFilters { get; set; }
		public Dictionary<string, string>? DrillThroughDateGrains { get; set; }
	}

	public class MatrixQueryOptions
	{
		public int PageNo { get; set; } = 1;
		public int PageSize { get; set; } = 10;
		public string? SearchTerm { get; set; }
		public string? SortBy { get; set; }
		public string? SortDirection { get; set; }
	}

	public class MatrixReportOutputResult
	{
		// Matrix-specific properties
		public string? ReportKey { get; set; }
		public string? ReportName { get; set; }
		public List<MatrixColumnHeaderNode> ColumnHeaders { get; set; } = [];
		public List<string> LeafColumnKeys { get; set; } = [];
		public List<MatrixRowResult> Rows { get; set; } = [];
		public Dictionary<string, decimal> ColumnGrandTotals { get; set; } = new(StringComparer.OrdinalIgnoreCase);
		public Dictionary<string, decimal> SubCategoryGrandTotals { get; set; } = new(StringComparer.OrdinalIgnoreCase);

		// Flat-mode properties (read by WidgetRenderer.renderTable via data.items)
		public List<Dictionary<string, object?>> Items { get; set; } = [];
		public Dictionary<string, object?> Aggregations { get; set; } = new(StringComparer.OrdinalIgnoreCase);

		// Shared Server-Side Pagination Metadata
		public int Page { get; set; } = 1;
		public int PageSize { get; set; } = 10;
		public int TotalCount { get; set; }
		public int TotalPages { get; set; } = 1;
		public bool HasPreviousPage => Page > 1;
		public bool HasNextPage => Page < TotalPages;
	}

	public class MatrixColumnHeaderNode
	{
		public string Key { get; set; } = default!;
		public string Label { get; set; } = default!;
		public int ColSpan { get; set; } = 1;
		public List<MatrixColumnHeaderNode> Children { get; set; } = [];
	}

	public class FlatReportOutputResult
	{
		public List<Dictionary<string, object?>> Items { get; set; } = [];
		public int TotalCount { get; set; }
		public int Page { get; set; } = 1;
		public int PageSize { get; set; } = 10;
		public Dictionary<string, object?> Aggregations { get; set; } = new(StringComparer.OrdinalIgnoreCase);
	}
}
