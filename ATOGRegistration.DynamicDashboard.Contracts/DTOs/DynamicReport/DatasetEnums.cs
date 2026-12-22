using System.Text.Json;
using System.Text.Json.Serialization;

namespace ATOGRegistration.DynamicDashboard.Contracts.DTOs.DynamicReport
{
	[JsonConverter(typeof(JsonStringEnumConverter))]
	public enum DatasetJoinType
	{
		Left = 1,
		Inner = 2,
		LeftLatest = 3,
		LeftAggregate = 4,
	}

	[JsonConverter(typeof(JsonStringEnumConverter))]
	public enum DatasetAggregateFunction
	{
		Count = 1,
		DistinctCount = 2,
		Sum = 3,
		Average = 4,
		Min = 5,
		Max = 6,
	}

	[JsonConverter(typeof(JsonStringEnumConverter))]
	public enum DatasetFilterOperator
	{
		Eq = 1,
		Neq = 2,
		Gt = 3,
		Gte = 4,
		Lt = 5,
		Lte = 6,
		Contains = 7,
		IsNull = 8,
		IsNotNull = 9,
	}

	[JsonConverter(typeof(JsonStringEnumConverter))]
	public enum DatasetFilterLogic
	{
		And = 1,
		Or = 2,
	}

	[JsonConverter(typeof(JsonStringEnumConverter))]
	public enum DatasetFieldDataType
	{
		String = 1,
		Number = 2,
		Date = 3,
		DateTime = 4,
		Boolean = 5,
	}

	[JsonConverter(typeof(JsonStringEnumConverter))]
	public enum DatasetFieldRole
	{
		Dimension = 1,
		Metric = 2,
		Date = 3,
	}

	[JsonConverter(typeof(JsonStringEnumConverter))]
	public enum DatasetSortDirection
	{
		Asc = 1,
		Desc = 2,
	}

	[JsonConverter(typeof(JsonStringEnumConverter))]
	public enum DatasetExpressionKind
	{
		None = 0,
		RowFormula = 1,
	}

	/// <summary>
	/// Backward-compatible JSON converter so both legacy strings ("eq", "neq", "gte")
	/// and enum names/integers deserialize into <see cref="DatasetFilterOperator"/>.
	/// </summary>
	public sealed class DatasetFilterOperatorJsonConverter : JsonConverter<DatasetFilterOperator>
	{
		public override DatasetFilterOperator Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
		{
			if (
				reader.TokenType == JsonTokenType.Number
				&& reader.TryGetInt32(out int intVal)
				&& Enum.IsDefined(typeof(DatasetFilterOperator), intVal)
			)
			{
				return (DatasetFilterOperator)intVal;
			}

			if (reader.TokenType == JsonTokenType.String)
			{
				string raw = (reader.GetString() ?? "eq").Trim();
				if (Enum.TryParse<DatasetFilterOperator>(raw, ignoreCase: true, out var parsed))
					return parsed;

				return raw.ToLowerInvariant() switch
				{
					"equals" or "=" or "==" => DatasetFilterOperator.Eq,
					"notequals" or "!=" or "<>" => DatasetFilterOperator.Neq,
					"greaterthan" or ">" => DatasetFilterOperator.Gt,
					"greaterthanorequal" or ">=" => DatasetFilterOperator.Gte,
					"lessthan" or "<" => DatasetFilterOperator.Lt,
					"lessthanorequal" or "<=" => DatasetFilterOperator.Lte,
					"like" => DatasetFilterOperator.Contains,
					"null" => DatasetFilterOperator.IsNull,
					"notnull" => DatasetFilterOperator.IsNotNull,
					_ => DatasetFilterOperator.Eq,
				};
			}

			return DatasetFilterOperator.Eq;
		}

		public override void Write(Utf8JsonWriter writer, DatasetFilterOperator value, JsonSerializerOptions options)
		{
			writer.WriteStringValue(value.ToString());
		}
	}
}
