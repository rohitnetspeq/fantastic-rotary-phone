using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace ATOGRegistration.DynamicDashboard.Contracts.DTOs.DynamicReport
{
	public class DatasetFieldMapping
	{
		[JsonPropertyName("key")]
		public string Key { get; set; } = string.Empty;

		[JsonPropertyName("label")]
		public string Label { get; set; } = string.Empty;

		[JsonPropertyName("sourcePath")]
		public string SourcePath { get; set; } = string.Empty; // "$formula" when ExpressionKind == RowFormula

		[JsonPropertyName("jsonPath")]
		public string? JsonPath { get; set; }

		[JsonPropertyName("dataType")]
		public string DataType { get; set; } = "string";

		[JsonPropertyName("role")]
		public string Role { get; set; } = "Dimension";

		[JsonPropertyName("slotName")]
		public string SlotName { get; set; } = string.Empty;

		[JsonPropertyName("aggregateFunction")]
		public DatasetAggregateFunction? AggregateFunction { get; set; }

		[JsonPropertyName("lookupEntityKey")]
		public string? LookupEntityKey { get; set; }

		[JsonPropertyName("lookupKeyProperty")]
		public string? LookupKeyProperty { get; set; }

		[JsonPropertyName("lookupDisplayProperty")]
		public string? LookupDisplayProperty { get; set; }

		// Row-Level Calculated Column
		[JsonPropertyName("expressionKind")]
		public DatasetExpressionKind ExpressionKind { get; set; } = DatasetExpressionKind.None;

		[JsonPropertyName("formula")]
		public string? Formula { get; set; }

		[JsonPropertyName("formatString")]
		public string? FormatString { get; set; }
	}

	public sealed class DatasetBaseFilter
	{
		[JsonPropertyName("sourcePath")]
		public string SourcePath { get; set; } = string.Empty;

		[JsonPropertyName("operator")]
		public DatasetFilterOperator Operator { get; set; } = DatasetFilterOperator.Eq;

		[JsonPropertyName("value")]
		public string? Value { get; set; }
	}

	public sealed class DatasetJoinDefinition
	{
		[JsonPropertyName("alias")]
		public string Alias { get; set; } = string.Empty; // e.g. "wf", "pay", "lic"

		[JsonPropertyName("targetEntityKey")]
		public string TargetEntityKey { get; set; } = string.Empty; // e.g. "Wf.WfInstance"

		[JsonPropertyName("joinType")]
		public DatasetJoinType JoinType { get; set; } = DatasetJoinType.Left;

		[JsonPropertyName("localKeyPath")]
		public string LocalKeyPath { get; set; } = string.Empty; // e.g. "Id" or "wf.ServiceId"

		[JsonPropertyName("foreignKeyPath")]
		public string ForeignKeyPath { get; set; } = string.Empty; // e.g. "SubjectId" or "Id"

		// Required for LeftLatest (e.g. "StartedOn" DESC)
		[JsonPropertyName("orderByPath")]
		public string? OrderByPath { get; set; }

		[JsonPropertyName("orderDirection")]
		public DatasetSortDirection OrderDirection { get; set; } = DatasetSortDirection.Desc;

		// Optional join-level filters (e.g. Status = 2, Environment = 1 on PayTransaction)
		[JsonPropertyName("filters")]
		public List<DatasetBaseFilter> Filters { get; set; } = new();

		[JsonPropertyName("filterLogic")]
		public DatasetFilterLogic FilterLogic { get; set; } = DatasetFilterLogic.And;
	}

	public sealed class DatasetDefinitionViewModel
	{
		[JsonPropertyName("datasetDefinitionID")]
		public long? DatasetDefinitionID { get; set; }

		[Required]
		[MaxLength(120)]
		[JsonPropertyName("datasetKey")]
		public string DatasetKey { get; set; } = string.Empty;

		[Required]
		[MaxLength(200)]
		[JsonPropertyName("displayName")]
		public string DisplayName { get; set; } = string.Empty;

		[MaxLength(500)]
		[JsonPropertyName("description")]
		public string? Description { get; set; }

		[Required]
		[MaxLength(150)]
		[JsonPropertyName("domainRootKey")]
		public string DomainRootKey { get; set; } = string.Empty;

		[JsonPropertyName("joins")]
		public List<DatasetJoinDefinition> Joins { get; set; } = new();

		[JsonPropertyName("fields")]
		public List<DatasetFieldMapping> Fields { get; set; } = new();

		[JsonPropertyName("baseFilters")]
		public List<DatasetBaseFilter> BaseFilters { get; set; } = new();


		[JsonPropertyName("isActive")]
		public bool IsActive { get; set; } = true;

		[JsonPropertyName("updatedOn")]
		public DateTime? UpdatedOn { get; set; }
	}
}
