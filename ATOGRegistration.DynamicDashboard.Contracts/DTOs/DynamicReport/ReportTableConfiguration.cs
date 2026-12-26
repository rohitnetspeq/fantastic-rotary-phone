using System.Text.Json;
using System.Text.Json.Serialization;

namespace ATOGRegistration.DynamicDashboard.Contracts.DTOs.DynamicReport
{
	public class DrillThroughConfiguration
	{
		[JsonPropertyName("enabled")]
		public bool Enabled { get; set; }

		[JsonPropertyName("pageSize")]
		public int PageSize { get; set; } = 15;

		[JsonPropertyName("showPagination")]
		public bool ShowPagination { get; set; } = true;

		[JsonPropertyName("showSearch")]
		public bool ShowSearch { get; set; } = true;

		[JsonPropertyName("columns")]
		public List<TableColumnConfiguration> Columns { get; set; } = [];
	}

	public class ReportTableConfiguration
	{
		[JsonPropertyName("renderMode")]
		public string RenderMode { get; set; } = "flat";

		[JsonPropertyName("pageSize")]
		public int PageSize { get; set; } = 10;

		[JsonPropertyName("showPagination")]
		public bool ShowPagination { get; set; } = true;

		[JsonPropertyName("showSearch")]
		public bool ShowSearch { get; set; } = true;

		[JsonPropertyName("enableDrillThrough")]
		public bool EnableDrillThrough { get; set; } = true;

		// Nullable to distinguish legacy configurations (property absent) from
		// configurations that explicitly opt in/out of the new drill-through settings.
		[JsonPropertyName("drillThroughConfiguration")]
		public DrillThroughConfiguration? DrillThroughConfiguration { get; set; }

		[JsonPropertyName("data")]
		public TableDataConfiguration Data { get; set; } = new();

		[JsonPropertyName("columns")]
		public List<TableColumnConfiguration> Columns { get; set; } = [];

		[JsonPropertyName("filters")]
		public List<TableFilterConfiguration> Filters { get; set; } = [];

		[JsonPropertyName("computedColumns")]
		public List<ComputedColumnConfiguration> ComputedColumns { get; set; } = [];

		[JsonPropertyName("presetFilters")]
		public List<PresetFilterConfiguration> PresetFilters { get; set; } = [];

		[JsonPropertyName("export")]
		public TableExportConfiguration? Export { get; set; }

		[JsonPropertyName("groupBy")]
		public List<string> GroupBy { get; set; } = [];

		[JsonPropertyName("groupByDateGrains")]
		public Dictionary<string, string>? GroupByDateGrains { get; set; }

		[JsonPropertyName("metricColumns")]
		public List<FlatMetricColumn> MetricColumns { get; set; } = [];

		[JsonPropertyName("matrix")]
		public MatrixTableConfiguration? Matrix { get; set; }
	}

	public class MatrixTableConfiguration
	{
		[JsonPropertyName("rowGroups")]
		public List<MatrixRowGroupConfiguration> RowGroups { get; set; } = [];

		[JsonPropertyName("columnGroups")]
		public List<MatrixColumnGroupConfiguration> ColumnGroups { get; set; } = [];

		[JsonPropertyName("metrics")]
		public List<MatrixMetricConfiguration> Metrics { get; set; } = [];

		[JsonPropertyName("showRowSubTotals")]
		public bool ShowRowSubTotals { get; set; } = true;

		[JsonPropertyName("showColumnSubTotals")]
		public bool ShowColumnSubTotals { get; set; } = true;

		[JsonPropertyName("showRowGrandTotal")]
		public bool ShowRowGrandTotal { get; set; } = true;

		[JsonPropertyName("showColumnGrandTotal")]
		public bool ShowColumnGrandTotal { get; set; } = true;

		[JsonPropertyName("columnSubTotalLabel")]
		public string ColumnSubTotalLabel { get; set; } = "Total";
	}

	public class MatrixRowGroupConfiguration
	{
		[JsonPropertyName("field")]
		public string Field { get; set; } = default!;

		[JsonPropertyName("label")]
		public string Label { get; set; } = default!;

		[JsonPropertyName("dateGrain")]
		public string? DateGrain { get; set; } // None | Day | Month | Quarter | Year

		[JsonPropertyName("sortByField")]
		public string? SortByField { get; set; }

		[JsonPropertyName("sortDirection")]
		public string SortDirection { get; set; } = "asc";
	}

	public class MatrixColumnGroupConfiguration
	{
		[JsonPropertyName("field")]
		public string Field { get; set; } = default!;

		[JsonPropertyName("label")]
		public string Label { get; set; } = default!;

		[JsonPropertyName("dateGrain")]
		public string? DateGrain { get; set; } // None | Day | Month | Quarter | Year

		[JsonPropertyName("sortByField")]
		public string? SortByField { get; set; }

		[JsonPropertyName("sortDirection")]
		public string SortDirection { get; set; } = "asc";

		[JsonPropertyName("expectedValues")]
		public List<MatrixExpectedValue>? ExpectedValues { get; set; }
	}

	public class MatrixExpectedValue
	{
		[JsonPropertyName("value")]
		public string Value { get; set; } = default!;

		[JsonPropertyName("label")]
		public string Label { get; set; } = default!;
	}

	public class MatrixMetricConfiguration
	{
		[JsonPropertyName("key")]
		public string Key { get; set; } = string.Empty;

		[JsonPropertyName("field")]
		public string Field { get; set; } = string.Empty;

		[JsonPropertyName("function")]
		public string Function { get; set; } = "Sum"; // Sum | Count | Average | Min | Max | DistinctCount | Formula

		[JsonPropertyName("label")]
		public string Label { get; set; } = string.Empty;

		[JsonPropertyName("format")]
		public string Format { get; set; } = "N0"; // N0 | N2 | P2

		[JsonPropertyName("formula")]
		public string? Formula { get; set; }

		[JsonPropertyName("showValueAs")]
		public string? ShowValueAs { get; set; } // None | PercentOfColumnTotal | PercentOfRowTotal | PercentOfGrandTotal | RunningTotal

		[JsonPropertyName("conditionalFormats")]
		public List<ConditionalFormatRule>? ConditionalFormats { get; set; }
	}

	public class TableDataConfiguration
	{
		[JsonPropertyName("itemsPath")]
		public string ItemsPath { get; set; } = "data.items";

		[JsonPropertyName("totalPath")]
		public string TotalPath { get; set; } = "data.totalCount";

		[JsonPropertyName("pagePath")]
		public string PagePath { get; set; } = "data.page";

		[JsonPropertyName("pageSizePath")]
		public string PageSizePath { get; set; } = "data.pageSize";
	}

	public class TableColumnConfiguration
	{
		[JsonPropertyName("key")]
		public string Key { get; set; } = default!;

		[JsonPropertyName("label")]
		public string Label { get; set; } = default!;

		[JsonPropertyName("visible")]
		public bool Visible { get; set; } = true;

		[JsonPropertyName("filterable")]
		public bool Filterable { get; set; }

		[JsonPropertyName("sortable")]
		public bool Sortable { get; set; }

		[JsonPropertyName("formatString")]
		public string? FormatString { get; set; }

		[JsonPropertyName("conditionalFormats")]
		public List<ConditionalFormatRule>? ConditionalFormats { get; set; }
	}

	public class TableFilterConfiguration
	{
		[JsonPropertyName("key")]
		public string Key { get; set; } = default!;

		[JsonPropertyName("label")]
		public string? Label { get; set; }

		[JsonPropertyName("type")]
		public string Type { get; set; } = "dropdown";

		[JsonPropertyName("datasetKey")]
		public string? DatasetKey { get; set; }

		[JsonPropertyName("datasetFieldKey")]
		public string? DatasetFieldKey { get; set; }

		[JsonPropertyName("dataProviderKey")]
		public string? DataProviderKey { get; set; }

		[JsonPropertyName("choices")]
		public List<JsonElement> Choices { get; set; } = [];

		[JsonPropertyName("dependsOn")]
		public string? DependsOn { get; set; }
	}

	public class ComputedColumnConfiguration
	{
		[JsonPropertyName("name")]
		public string Name { get; set; } = default!;

		[JsonPropertyName("label")]
		public string Label { get; set; } = default!;

		[JsonPropertyName("fields")]
		public List<string> Fields { get; set; } = [];

		[JsonPropertyName("separator")]
		public string? Separator { get; set; }
	}

	public class PresetFilterConfiguration
	{
		[JsonPropertyName("key")]
		public string Key { get; set; } = default!;

		[JsonPropertyName("value")]
		public JsonElement Value { get; set; }

		[JsonPropertyName("valueType")]
		public string? ValueType { get; set; }

		[JsonPropertyName("dataProviderKey")]
		public string? DataProviderKey { get; set; }

		[JsonPropertyName("dependsOn")]
		public string? DependsOn { get; set; }
	}

	public class TableExportConfiguration
	{
		[JsonPropertyName("enabled")]
		public bool Enabled { get; set; }

		[JsonPropertyName("dataProviderKey")]
		public string? DataProviderKey { get; set; }
	}

	public class FlatMetricColumn
	{
		[JsonPropertyName("key")]
		public string Key { get; set; } = string.Empty;

		[JsonPropertyName("field")]
		public string Field { get; set; } = string.Empty;

		[JsonPropertyName("function")]
		public string Function { get; set; } = "Sum"; // Sum | Count | Average | Min | Max | DistinctCount | Formula

		[JsonPropertyName("label")]
		public string Label { get; set; } = string.Empty;

		[JsonPropertyName("formula")]
		public string? Formula { get; set; }

		[JsonPropertyName("formatString")]
		public string? FormatString { get; set; } // N0 | N2 | P2

		[JsonPropertyName("showValueAs")]
		public string? ShowValueAs { get; set; } // None | PercentOfGrandTotal | RunningTotal

		[JsonPropertyName("conditionalFormats")]
		public List<ConditionalFormatRule>? ConditionalFormats { get; set; }
	}

	public class ConditionalFormatRule
	{
		[JsonPropertyName("operator")]
		public string Operator { get; set; } = "Gte"; // Gt | Gte | Lt | Lte | Eq | Between

		[JsonPropertyName("value")]
		public string? Value { get; set; }

		[JsonPropertyName("valueTo")]
		public decimal? ValueTo { get; set; }

		[JsonPropertyName("badgeClass")]
		public string BadgeClass { get; set; } = "bg-label-success"; // bg-label-success | bg-label-warning | bg-label-danger | bg-label-info
	}
}
