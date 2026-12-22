using System.Text.Json;
using ATOGRegistration.DynamicDashboard.Contracts.DTOs.DynamicReport;
using ATOGRegistration.DynamicDashboard.Contracts.ViewModels.Report;

namespace ATOGRegistration.DynamicDashboard.Services
{
	internal sealed class DatasetSlotTranslator
	{
		private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);

		private readonly Dictionary<string, string> _keyToSlot;
		private readonly Dictionary<string, string> _slotToKey;

		public DatasetSlotTranslator(IEnumerable<DatasetFieldMapping> fields)
		{
			_keyToSlot = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			_slotToKey = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

			foreach (var f in fields)
			{
				if (!string.IsNullOrWhiteSpace(f.Key) && !string.IsNullOrWhiteSpace(f.SlotName))
				{
					_keyToSlot[f.Key.Trim()] = f.SlotName.Trim();
					_slotToKey[f.SlotName.Trim()] = f.Key.Trim();
				}
			}
		}

		public string ToSlot(string fieldKey) =>
			!string.IsNullOrWhiteSpace(fieldKey) && _keyToSlot.TryGetValue(fieldKey.Trim(), out var slot) ? slot : fieldKey;

		public string ToKey(string slotOrKey) =>
			!string.IsNullOrWhiteSpace(slotOrKey) && _slotToKey.TryGetValue(slotOrKey.Trim(), out var key) ? key : slotOrKey;

		public ReportTableConfiguration TranslateTableConfig(ReportTableConfiguration? source)
		{
			var clone = Clone(source) ?? new ReportTableConfiguration();

			var formulaColKeys = new HashSet<string>(
				(clone.MetricColumns ?? [])
					.Where(mc =>
						!string.IsNullOrWhiteSpace(mc.Formula) || string.Equals(mc.Function, "Formula", StringComparison.OrdinalIgnoreCase)
					)
					.Select(mc => mc.Key),
				StringComparer.OrdinalIgnoreCase
			);

			if (clone.Columns != null)
			{
				foreach (var col in clone.Columns)
				{
					if (!formulaColKeys.Contains(col.Key))
						col.Key = ToSlot(col.Key);
				}
			}

			// Drill-through columns are configured using dataset field keys,
			// but the report engine operates on dataset slot names.
			if (clone.DrillThroughConfiguration?.Columns != null)
			{
				foreach (var col in clone.DrillThroughConfiguration.Columns)
				{
					if (col != null && !string.IsNullOrWhiteSpace(col.Key))
						col.Key = ToSlot(col.Key);
				}
			}

			if (clone.GroupBy != null)
				clone.GroupBy = clone.GroupBy.Select(ToSlot).ToList();

			if (clone.GroupByDateGrains != null)
			{
				var translatedGrains = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

				foreach (var (key, value) in clone.GroupByDateGrains)
					translatedGrains[ToSlot(key)] = value;

				clone.GroupByDateGrains = translatedGrains;
			}

			if (clone.MetricColumns != null)
			{
				foreach (var mc in clone.MetricColumns)
				{
					bool isFormula =
						!string.IsNullOrWhiteSpace(mc.Formula) || string.Equals(mc.Function, "Formula", StringComparison.OrdinalIgnoreCase);

					if (isFormula)
					{
						mc.Formula = TranslateFormula(mc.Formula);
					}
					else if (!string.IsNullOrWhiteSpace(mc.Field))
					{
						mc.Field = ToSlot(mc.Field);
					}
				}
			}

			if (clone.Filters != null)
			{
				foreach (var flt in clone.Filters)
					flt.Key = ToSlot(flt.Key);
			}

			if (clone.PresetFilters != null)
			{
				foreach (var pf in clone.PresetFilters)
					pf.Key = ToSlot(pf.Key);
			}

			if (clone.Matrix != null)
			{
				if (clone.Matrix.RowGroups != null)
				{
					foreach (var rg in clone.Matrix.RowGroups)
					{
						rg.Field = ToSlot(rg.Field);

						if (!string.IsNullOrWhiteSpace(rg.SortByField))
							rg.SortByField = ToSlot(rg.SortByField);
					}
				}

				if (clone.Matrix.ColumnGroups != null)
				{
					foreach (var cg in clone.Matrix.ColumnGroups)
					{
						cg.Field = ToSlot(cg.Field);

						if (!string.IsNullOrWhiteSpace(cg.SortByField))
							cg.SortByField = ToSlot(cg.SortByField);
					}
				}

				if (clone.Matrix.Metrics != null)
				{
					foreach (var metric in clone.Matrix.Metrics)
					{
						bool isFormula =
							!string.IsNullOrWhiteSpace(metric.Formula)
							|| string.Equals(metric.Function, "Formula", StringComparison.OrdinalIgnoreCase);

						if (isFormula)
						{
							metric.Formula = TranslateFormula(metric.Formula);
						}
						else if (!string.IsNullOrWhiteSpace(metric.Field))
						{
							metric.Field = ToSlot(metric.Field);
						}
					}
				}
			}

			return clone;
		}

		public AggregationConfiguration? TranslateAggregationConfig(AggregationConfiguration? source)
		{
			if (source == null)
				return null;

			var clone = Clone(source)!;

			if (clone.Aggregations != null)
			{
				foreach (var agg in clone.Aggregations)
				{
					bool isFormula =
						!string.IsNullOrWhiteSpace(agg.Formula)
						|| string.Equals(agg.Function, "Formula", StringComparison.OrdinalIgnoreCase);

					if (isFormula)
					{
						agg.Formula = TranslateFormula(agg.Formula);
					}
					else if (!string.IsNullOrWhiteSpace(agg.Field))
					{
						agg.Field = ToSlot(agg.Field);
					}

					if (agg.GroupBy != null)
						agg.GroupBy = agg.GroupBy.Select(ToSlot).ToList();
				}
			}

			return clone;
		}

		public Dictionary<string, object?>? TranslateFilters(IDictionary<string, object?>? filters)
		{
			if (filters == null)
				return null;
			var mapped = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
			foreach (var kv in filters)
				mapped[ToSlot(kv.Key)] = kv.Value;
			return mapped;
		}

		public MatrixQueryOptions? TranslateQuery(MatrixQueryOptions? query)
		{
			if (query == null)
				return null;
			var clone = Clone(query)!;
			if (!string.IsNullOrWhiteSpace(clone.SortBy))
				clone.SortBy = ToSlot(clone.SortBy);
			return clone;
		}

		public string? TranslateFormula(string? formula)
		{
			if (string.IsNullOrWhiteSpace(formula))
				return formula;

			var result = new System.Text.StringBuilder(formula.Length);

			char quote = '\0';

			for (int i = 0; i < formula.Length; i++)
			{
				char current = formula[i];

				// Preserve quoted string literals.
				if (quote != '\0')
				{
					result.Append(current);

					// Handle escaped characters.
					if (current == '\\' && i + 1 < formula.Length)
					{
						result.Append(formula[++i]);
						continue;
					}

					// Handle doubled quote characters.
					if (current == quote)
					{
						if (i + 1 < formula.Length && formula[i + 1] == quote)
						{
							result.Append(formula[++i]);
							continue;
						}

						quote = '\0';
					}

					continue;
				}

				// Enter a quoted string literal.
				if (current == '\'' || current == '"')
				{
					quote = current;
					result.Append(current);
					continue;
				}

				// Translate bracketed field references.
				if (current == '[')
				{
					int closingBracket = formula.IndexOf(']', i + 1);

					if (closingBracket >= 0)
					{
						string fieldKey = formula.Substring(i + 1, closingBracket - i - 1);

						string translatedField = ToSlot(fieldKey.Trim());

						result.Append('[');
						result.Append(translatedField);
						result.Append(']');

						i = closingBracket;
						continue;
					}
				}

				result.Append(current);
			}

			return result.ToString();
		}

		public void RestoreMatrixResultKeys(MatrixReportOutputResult result)
		{
			if (result == null)
				return;

			if (result.Rows != null)
			{
				foreach (var row in result.Rows)
				{
					if (row.RowDimensions == null)
						continue;
					var restored = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
					foreach (var kv in row.RowDimensions)
						restored[ToKey(kv.Key)] = kv.Value;
					row.RowDimensions = restored;
				}
			}

			RestoreAggregationKeys(result.Aggregations);
		}

		public void RestoreFlatResultKeys(MatrixReportOutputResult result)
		{
			if (result == null)
				return;

			if (result.Items != null)
			{
				for (int i = 0; i < result.Items.Count; i++)
				{
					var row = result.Items[i];
					if (row == null)
						continue;
					var restored = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
					foreach (var kv in row)
						restored[ToKey(kv.Key)] = kv.Value;
					result.Items[i] = restored;
				}
			}

			RestoreAggregationKeys(result.Aggregations);
		}

		private void RestoreAggregationKeys(Dictionary<string, object?>? aggregations)
		{
			if (aggregations == null || aggregations.Count == 0)
				return;

			foreach (var aggKey in aggregations.Keys.ToList())
			{
				if (aggregations[aggKey] is IEnumerable<IDictionary<string, object?>> groupedRows)
				{
					var remappedList = new List<Dictionary<string, object?>>();
					foreach (var row in groupedRows)
					{
						var remappedRow = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
						foreach (var kv in row)
							remappedRow[ToKey(kv.Key)] = kv.Value;
						remappedList.Add(remappedRow);
					}
					aggregations[aggKey] = remappedList;
				}
			}
		}

		private static T? Clone<T>(T? value)
		{
			if (value == null)
				return default;
			var json = JsonSerializer.Serialize(value, JsonOpts);
			return JsonSerializer.Deserialize<T>(json, JsonOpts);
		}
	}
}
