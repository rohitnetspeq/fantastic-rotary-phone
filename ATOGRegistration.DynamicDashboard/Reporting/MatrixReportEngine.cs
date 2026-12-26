using System.Collections.Concurrent;
using System.Linq.Expressions;
using System.Reflection;
using ATOGRegistration.DynamicDashboard.Contracts;
using ATOGRegistration.DynamicDashboard.Contracts.DTOs.DynamicReport;
using ATOGRegistration.DynamicDashboard.Contracts.ViewModels.Report;

namespace ATOGRegistration.DynamicDashboard.Reporting;

public static class MatrixReportEngine
{
	private static readonly ConcurrentDictionary<string, MethodInfo> SingleMetricMethodCache = new();
	private static readonly ConcurrentDictionary<string, MethodInfo> MultiMetricMethodCache = new();
	private static readonly ConcurrentDictionary<PropertyInfo, Func<object, object?>> GetterCache = new();

	private static readonly HashSet<string> CoalesceableFunctions = new(StringComparer.OrdinalIgnoreCase)
	{
		"sum",
		"count",
		"average",
		"avg",
		"min",
		"max",
	};

	// =========================================================================
	// 1. SQL-PUSHED FLAT EXECUTION
	// =========================================================================
	public static async Task<MatrixReportOutputResult> ExecuteFlatAsync<TFact>(
		IQueryable<TFact> query,
		string? reportKey,
		string? reportName,
		ReportTableConfiguration tableConfig,
		AggregationConfiguration? aggregationConfig,
		Dictionary<string, object?>? runtimeFilters,
		MatrixQueryOptions? queryOptions = null,
		CancellationToken cancellationToken = default,
		bool projectConfiguredColumnsOnly = false
	)
		where TFact : class, IFactRow
	{
		var props = SqlQueryEngine.GetPropertyMap<TFact>();

		// 1. SQL WHERE (Filters)
		query = SqlQueryEngine.ApplyFilters(query, props, runtimeFilters);

		// 2. SQL LIKE (Search)
		if (tableConfig.ShowSearch && !string.IsNullOrWhiteSpace(queryOptions?.SearchTerm))
		{
			var searchKeys =
				tableConfig.GroupBy.Count > 0 ? tableConfig.GroupBy : tableConfig.Columns.Where(c => c.Visible).Select(c => c.Key);

			var searchableProps = searchKeys
				.Select(k => props.TryGetValue(k, out var p) ? p : null)
				.Where(p => p != null)
				.Cast<PropertyInfo>();

			query = SqlQueryEngine.ApplySearch(query, searchableProps, queryOptions.SearchTerm);
		}

		try
		{
			return await ExecuteFlatCoreAsync(
				query,
				props,
				reportKey,
				reportName,
				tableConfig,
				aggregationConfig,
				queryOptions,
				cancellationToken,
				projectConfiguredColumnsOnly
			);
		}
		catch (Exception ex) when (IsSubqueryAggregateException(ex))
		{
			var materialized = await SqlQueryEngine.MaterializeForInMemoryFallbackAsync(query, cancellationToken);
			return await ExecuteFlatCoreAsync(
				materialized.AsQueryable(),
				props,
				reportKey,
				reportName,
				tableConfig,
				aggregationConfig,
				queryOptions,
				cancellationToken,
				projectConfiguredColumnsOnly
			);
		}
	}

	private static async Task<MatrixReportOutputResult> ExecuteFlatCoreAsync<TFact>(
		IQueryable<TFact> query,
		Dictionary<string, PropertyInfo> props,
		string? reportKey,
		string? reportName,
		ReportTableConfiguration tableConfig,
		AggregationConfiguration? aggregationConfig,
		MatrixQueryOptions? queryOptions,
		CancellationToken cancellationToken,
		bool projectConfiguredColumnsOnly
	)
		where TFact : class, IFactRow
	{
		// 3. Summary Cards (Across complete filtered dataset)
		var aggregations = await SqlQueryEngine.ExecuteSqlAggregationsAsync(query, props, aggregationConfig, cancellationToken);

		int pageSize = projectConfiguredColumnsOnly
			? (tableConfig.PageSize > 0 ? tableConfig.PageSize : 15)
			: ((queryOptions?.PageSize is > 0) ? queryOptions.PageSize : (tableConfig.PageSize > 0 ? tableConfig.PageSize : 10));

		int page = (queryOptions?.PageNo is > 0) ? queryOptions.PageNo : 1;

		// =========================================================================
		// BRANCH A: GROUPED FLAT REPORT
		// =========================================================================
		if (tableConfig.GroupBy != null && tableConfig.GroupBy.Count > 0)
		{
			var groupProps = tableConfig
				.GroupBy.Distinct(StringComparer.OrdinalIgnoreCase)
				.Select(k => SqlQueryEngine.GetRequiredProperty(props, k))
				.Take(8)
				.ToList();

			var dateGrains = tableConfig.GroupByDateGrains;

			var metrics =
				tableConfig.MetricColumns.Count > 0
					? tableConfig.MetricColumns
					:
					[
						new FlatMetricColumn
						{
							Key = "RecordCount",
							Field = "",
							Function = "Count",
							Label = "Count",
						},
					];

			var mergedRows = new Dictionary<string, Dictionary<string, object?>>(StringComparer.OrdinalIgnoreCase);

			var standardMetrics = new List<(FlatMetricColumn Metric, PropertyInfo? Prop, string Fn)>();
			var distinctMetrics = new List<(FlatMetricColumn Metric, PropertyInfo? Prop, string Fn)>();
			var formulaMetrics = new List<(FlatMetricColumn Metric, Func<IReadOnlyDictionary<string, decimal>, decimal> Eval)>();
			var stringFormulaMetrics = new List<(FlatMetricColumn Metric, Func<IReadOnlyDictionary<string, object?>, string> Eval)>();

			foreach (var metric in metrics)
			{
				if (
					!string.IsNullOrWhiteSpace(metric.Formula)
					|| string.Equals(metric.Function, "Formula", StringComparison.OrdinalIgnoreCase)
				)
				{
					if (!string.IsNullOrWhiteSpace(metric.Formula))
					{
						bool isStringFormula =
							metric.Formula.TrimStart().StartsWith("CONCAT(", StringComparison.OrdinalIgnoreCase)
							|| string.Equals(metric.FormatString, "Text", StringComparison.OrdinalIgnoreCase);

						if (isStringFormula)
						{
							stringFormulaMetrics.Add((metric, DatasetFormulaEngine.CompileStringMeasureEvaluator(metric.Formula)));
						}
						else
						{
							formulaMetrics.Add((metric, DatasetFormulaEngine.CompileMeasureEvaluator(metric.Formula)));
						}
					}

					continue;
				}

				PropertyInfo? metricProp =
					!string.IsNullOrWhiteSpace(metric.Field) && props.TryGetValue(metric.Field, out var mp) ? mp : null;

				string fn = (metric.Function ?? "Count").Trim().ToLowerInvariant();

				if (CoalesceableFunctions.Contains(fn) && standardMetrics.Count < 8)
				{
					standardMetrics.Add((metric, metricProp, fn));
				}
				else
				{
					distinctMetrics.Add((metric, metricProp, fn));
				}
			}

			const string internalGroupingMetricKey = "__internal_group_count__";
			bool usesInternalGroupingMetric = false;

			if (standardMetrics.Count == 0 && distinctMetrics.Count == 0)
			{
				standardMetrics.Add(
					(
						new FlatMetricColumn
						{
							Key = internalGroupingMetricKey,
							Field = "",
							Function = "Count",
							Label = "",
						},
						null,
						"count"
					)
				);

				usesInternalGroupingMetric = true;
			}

			if (standardMetrics.Count > 0)
			{
				var multiBuckets = await ExecuteSqlMultiMetricGroupByAsync(
					query,
					groupProps,
					dateGrains,
					standardMetrics,
					cancellationToken
				);

				foreach (var bucket in multiBuckets)
				{
					string compositeKey = BuildCompositeKey(groupProps, bucket.Dimensions);

					if (!mergedRows.TryGetValue(compositeKey, out var rowDict))
					{
						rowDict = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);

						foreach (var gp in groupProps)
						{
							rowDict[gp.Name] = bucket.Dimensions[gp.Name];
						}

						mergedRows[compositeKey] = rowDict;
					}

					foreach (var kvp in bucket.Values)
					{
						rowDict[kvp.Key] = kvp.Value;
					}
				}
			}

			foreach (var (metric, metricProp, fn) in distinctMetrics)
			{
				var sqlBuckets = await ExecuteSqlMatrixGroupByAsync(query, groupProps, dateGrains, metricProp, fn, cancellationToken);

				foreach (var bucket in sqlBuckets)
				{
					string compositeKey = BuildCompositeKey(groupProps, bucket.Dimensions);

					if (!mergedRows.TryGetValue(compositeKey, out var rowDict))
					{
						rowDict = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);

						foreach (var gp in groupProps)
						{
							rowDict[gp.Name] = bucket.Dimensions[gp.Name];
						}

						mergedRows[compositeKey] = rowDict;
					}

					rowDict[metric.Key] = bucket.Value;
				}
			}

			if (usesInternalGroupingMetric)
			{
				foreach (var rowDict in mergedRows.Values)
				{
					rowDict.Remove(internalGroupingMetricKey);
				}
			}

			if (formulaMetrics.Count > 0)
			{
				foreach (var rowDict in mergedRows.Values)
				{
					var ctx = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);

					foreach (var kv in rowDict)
					{
						if (kv.Value is decimal d)
						{
							ctx[kv.Key] = d;
						}
					}

					foreach (var (fm, eval) in formulaMetrics)
					{
						decimal computed = Math.Round(eval(ctx), 4);

						ctx[fm.Key] = computed;
						rowDict[fm.Key] = computed;
					}
				}
			}

			IEnumerable<Dictionary<string, object?>> groupedList = mergedRows.Values;

			// Sort grouped rows BEFORE running window calculations
			if (!string.IsNullOrWhiteSpace(queryOptions?.SortBy))
			{
				bool desc = string.Equals(queryOptions.SortDirection, "desc", StringComparison.OrdinalIgnoreCase);

				groupedList = desc
					? groupedList.OrderByDescending(r => r.TryGetValue(queryOptions.SortBy, out var v) ? v : null)
					: groupedList.OrderBy(r => r.TryGetValue(queryOptions.SortBy, out var v) ? v : null);
			}

			var finalGrouped = groupedList.ToList();

			ApplyFlatWindowCalculations(finalGrouped, metrics);

			if (stringFormulaMetrics.Count > 0)
			{
				foreach (var rowDict in finalGrouped)
				{
					foreach (var (sfm, evalStr) in stringFormulaMetrics)
					{
						rowDict[sfm.Key] = evalStr(rowDict);
					}
				}
			}

			int groupedTotal = finalGrouped.Count;
			int groupedTotalPages = tableConfig.ShowPagination ? Math.Max(1, (int)Math.Ceiling(groupedTotal / (double)pageSize)) : 1;

			if (page > groupedTotalPages)
			{
				page = groupedTotalPages;
			}

			var pagedGrouped = tableConfig.ShowPagination ? finalGrouped.Skip((page - 1) * pageSize).Take(pageSize).ToList() : finalGrouped;

			return new MatrixReportOutputResult
			{
				ReportKey = reportKey,
				ReportName = reportName,
				Items = pagedGrouped,
				TotalCount = groupedTotal,
				Page = page,
				PageSize = pageSize,
				TotalPages = groupedTotalPages,
				Aggregations = aggregations,
			};
		}

		// =========================================================================
		// BRANCH B: RAW DETAIL FLAT REPORT (Un-grouped row listing)
		// =========================================================================
		int totalCount = await query.CountSmartAsync(cancellationToken);
		query = SqlQueryEngine.ApplySorting(query, props, queryOptions?.SortBy, queryOptions?.SortDirection);

		int totalPages = tableConfig.ShowPagination ? Math.Max(1, (int)Math.Ceiling(totalCount / (double)pageSize)) : 1;
		if (page > totalPages)
			page = totalPages;

		var pagedRows = tableConfig.ShowPagination
			? await query.Skip((page - 1) * pageSize).Take(pageSize).ToListSmartAsync(cancellationToken)
			: await query.ToListSmartAsync(cancellationToken);

		var configuredColumnKeys = (tableConfig.Columns ?? [])
			.Where(c => c != null && !string.IsNullOrWhiteSpace(c.Key) && (!projectConfiguredColumnsOnly || c.Visible))
			.Select(c => c.Key.Trim())
			.Distinct(StringComparer.OrdinalIgnoreCase)
			.ToList();

		var projectionProperties = projectConfiguredColumnsOnly
			? tableConfig
				.Columns.Where(c => c.Visible && !string.IsNullOrWhiteSpace(c.Key))
				.Select(c => SqlQueryEngine.GetRequiredProperty(props, c.Key))
				.Distinct()
				.ToList()
			: (configuredColumnKeys.Count > 0
				? configuredColumnKeys
					.Select(k => props.TryGetValue(k, out var p) ? p : null)
					.Where(p => p != null)
					.Cast<PropertyInfo>()
					.Distinct()
					.ToList()
				: props.Values.ToList());

		if (projectConfiguredColumnsOnly && projectionProperties.Count == 0)
			throw new InvalidOperationException("No visible columns are available for the requested flat projection.");

		var compiledProps = projectionProperties.Select(p => (p.Name, Getter: GetCompiledGetter(p))).ToArray();

		var rawFormulaCols = new List<(FlatMetricColumn Metric, Func<IReadOnlyDictionary<string, decimal>, decimal> Eval)>();
		var rawStringFormulaCols = new List<(FlatMetricColumn Metric, Func<IReadOnlyDictionary<string, object?>, string> Eval)>();

		if (tableConfig.MetricColumns != null)
		{
			foreach (var mc in tableConfig.MetricColumns)
			{
				if (string.IsNullOrWhiteSpace(mc.Formula))
					continue;

				bool isStr =
					mc.Formula.TrimStart().StartsWith("CONCAT(", StringComparison.OrdinalIgnoreCase)
					|| string.Equals(mc.FormatString, "Text", StringComparison.OrdinalIgnoreCase);

				if (isStr)
					rawStringFormulaCols.Add((mc, DatasetFormulaEngine.CompileStringMeasureEvaluator(mc.Formula)));
				else
					rawFormulaCols.Add((mc, DatasetFormulaEngine.CompileMeasureEvaluator(mc.Formula)));
			}
		}

		var items = pagedRows
			.Select(row =>
			{
				var dict = new Dictionary<string, object?>(
					compiledProps.Length + rawFormulaCols.Count + rawStringFormulaCols.Count,
					StringComparer.OrdinalIgnoreCase
				);
				for (int i = 0; i < compiledProps.Length; i++)
					dict[compiledProps[i].Name] = compiledProps[i].Getter(row);

				if (rawFormulaCols.Count > 0)
				{
					var numCtx = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
					foreach (var kv in dict)
					{
						if (kv.Value is decimal d)
							numCtx[kv.Key] = d;
						else if (kv.Value is int iv)
							numCtx[kv.Key] = iv;
						else if (kv.Value is long lv)
							numCtx[kv.Key] = lv;
						else if (kv.Value is double dv)
							numCtx[kv.Key] = (decimal)dv;
					}

					foreach (var (fm, eval) in rawFormulaCols)
					{
						decimal computed = Math.Round(eval(numCtx), 4);
						numCtx[fm.Key] = computed;
						dict[fm.Key] = computed;
					}
				}

				if (rawStringFormulaCols.Count > 0)
				{
					foreach (var (sfm, evalStr) in rawStringFormulaCols)
						dict[sfm.Key] = evalStr(dict);
				}

				return dict;
			})
			.ToList();

		if (rawFormulaCols.Count > 0)
			ApplyFlatWindowCalculations(items, tableConfig.MetricColumns!);

		if (configuredColumnKeys.Count > 0)
		{
			var allowedKeys = new HashSet<string>(configuredColumnKeys, StringComparer.OrdinalIgnoreCase);
			if (tableConfig.MetricColumns != null)
			{
				foreach (var mc in tableConfig.MetricColumns)
				{
					if (!string.IsNullOrWhiteSpace(mc.Key))
						allowedKeys.Add(mc.Key.Trim());
				}
			}

			foreach (var dict in items)
			{
				foreach (var k in dict.Keys.Where(k => !allowedKeys.Contains(k)).ToList())
					dict.Remove(k);
			}
		}

		return new MatrixReportOutputResult
		{
			ReportKey = reportKey,
			ReportName = reportName,
			Items = items,
			TotalCount = totalCount,
			Page = page,
			PageSize = pageSize,
			TotalPages = totalPages,
			Aggregations = aggregations,
		};
	}

		// 2. SQL-PUSHED MULTI-METRIC MATRIX EXECUTION
	// =========================================================================
	public static async Task<MatrixReportOutputResult> ExecuteAsync<TFact>(
		IQueryable<TFact> query,
		string reportKey,
		string reportName,
		ReportTableConfiguration tableConfig,
		AggregationConfiguration? aggregationConfig,
		Dictionary<string, object?>? runtimeFilters,
		MatrixQueryOptions? queryOptions = null,
		CancellationToken cancellationToken = default
	)
		where TFact : class, IFactRow
	{
		var matrixConfig = tableConfig.Matrix ?? throw new InvalidOperationException("Matrix configuration is missing on this report.");

		var props = SqlQueryEngine.GetPropertyMap<TFact>();

		// 1. SQL WHERE (Filters)
		query = SqlQueryEngine.ApplyFilters(query, props, runtimeFilters);

		// 2. SQL LIKE (Search across configured RowGroups)
		if (tableConfig.ShowSearch && !string.IsNullOrWhiteSpace(queryOptions?.SearchTerm))
		{
			var rowSearchProps = matrixConfig.RowGroups.Select(rg => SqlQueryEngine.GetRequiredProperty(props, rg.Field));
			query = SqlQueryEngine.ApplySearch(query, rowSearchProps, queryOptions.SearchTerm);
		}

		try
		{
			return await ExecuteMatrixCoreAsync(
				query,
				props,
				matrixConfig,
				reportKey,
				reportName,
				tableConfig,
				aggregationConfig,
				queryOptions,
				cancellationToken
			);
		}
		catch (Exception ex) when (IsSubqueryAggregateException(ex))
		{
			// SQL Server 130: scalar subquery inside DynamicFactRow projection cannot be wrapped in SQL GROUP BY / SUM.
			// Materialize the already-filtered projection and execute the exact same matrix pipeline in memory.
			var materialized = await SqlQueryEngine.MaterializeForInMemoryFallbackAsync(query, cancellationToken);
			return await ExecuteMatrixCoreAsync(
				materialized.AsQueryable(),
				props,
				matrixConfig,
				reportKey,
				reportName,
				tableConfig,
				aggregationConfig,
				queryOptions,
				cancellationToken
			);
		}
	}

	private static async Task<MatrixReportOutputResult> ExecuteMatrixCoreAsync<TFact>(
		IQueryable<TFact> query,
		Dictionary<string, PropertyInfo> props,
		MatrixTableConfiguration matrixConfig,
		string reportKey,
		string reportName,
		ReportTableConfiguration tableConfig,
		AggregationConfiguration? aggregationConfig,
		MatrixQueryOptions? queryOptions,
		CancellationToken cancellationToken
	)
		where TFact : class, IFactRow
	{
		// 3. Collect all dimension & sort fields + date grains needed for SQL GROUP BY
		var primaryColGroup =
			matrixConfig.ColumnGroups.ElementAtOrDefault(0)
			?? throw new InvalidOperationException("At least one ColumnGroup is required for a Matrix report.");
		var subColGroup = matrixConfig.ColumnGroups.ElementAtOrDefault(1);

		var metrics =
			(matrixConfig.Metrics != null && matrixConfig.Metrics.Count > 0)
				? matrixConfig.Metrics
				:
				[
					new MatrixMetricConfiguration
					{
						Key = "count",
						Field = "",
						Function = "Count",
						Label = "Total",
						Format = "N0",
					},
				];

		for (int i = 0; i < metrics.Count; i++)
		{
			if (string.IsNullOrWhiteSpace(metrics[i].Key))
				metrics[i].Key = $"metric_{i}";
		}

		bool isMultiMetric = metrics.Count > 1;

		var dateGrains = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		var groupFieldNames = new List<string>();

		foreach (var rg in matrixConfig.RowGroups)
		{
			groupFieldNames.Add(rg.Field);
			if (!string.IsNullOrWhiteSpace(rg.DateGrain))
				dateGrains[rg.Field] = rg.DateGrain;
			if (!string.IsNullOrWhiteSpace(rg.SortByField))
				groupFieldNames.Add(rg.SortByField);
		}

		groupFieldNames.Add(primaryColGroup.Field);
		if (!string.IsNullOrWhiteSpace(primaryColGroup.DateGrain))
			dateGrains[primaryColGroup.Field] = primaryColGroup.DateGrain;
		if (!string.IsNullOrWhiteSpace(primaryColGroup.SortByField))
			groupFieldNames.Add(primaryColGroup.SortByField);

		if (subColGroup != null)
		{
			groupFieldNames.Add(subColGroup.Field);
			if (!string.IsNullOrWhiteSpace(subColGroup.DateGrain))
				dateGrains[subColGroup.Field] = subColGroup.DateGrain;
			if (!string.IsNullOrWhiteSpace(subColGroup.SortByField))
				groupFieldNames.Add(subColGroup.SortByField);
		}

		var distinctGroupProps = groupFieldNames
			.Distinct(StringComparer.OrdinalIgnoreCase)
			.Select(name => SqlQueryEngine.GetRequiredProperty(props, name))
			.Take(8)
			.ToList();

		// 4. Partition metrics: SQL-evaluated base metrics vs post-aggregation Formula metrics
		var baseMetrics = new List<MatrixMetricConfiguration>();
		var standardMetrics = new List<(FlatMetricColumn Metric, PropertyInfo? Prop, string Fn)>();
		var distinctMetrics = new List<(MatrixMetricConfiguration Metric, PropertyInfo? Prop, string Fn)>();
		var matrixFormulaMetrics = new List<(MatrixMetricConfiguration Metric, Func<IReadOnlyDictionary<string, decimal>, decimal> Eval)>();

		foreach (var m in metrics)
		{
			if (!string.IsNullOrWhiteSpace(m.Formula) || string.Equals(m.Function, "Formula", StringComparison.OrdinalIgnoreCase))
			{
				if (!string.IsNullOrWhiteSpace(m.Formula))
					matrixFormulaMetrics.Add((m, DatasetFormulaEngine.CompileMeasureEvaluator(m.Formula)));
				continue;
			}

			baseMetrics.Add(m);

			var mProp = !string.IsNullOrWhiteSpace(m.Field) && props.TryGetValue(m.Field, out var p) ? p : null;
			string fn = (m.Function ?? "Sum").Trim().ToLowerInvariant();

			if (CoalesceableFunctions.Contains(fn) && standardMetrics.Count < 8)
			{
				standardMetrics.Add(
					(
						new FlatMetricColumn
						{
							Key = m.Key,
							Field = m.Field,
							Function = m.Function,
							Label = m.Label,
						},
						mProp,
						fn
					)
				);
			}
			else
			{
				distinctMetrics.Add((m, mProp, fn));
			}
		}

		bool hasAverageMetric = baseMetrics.Any(m =>
			string.Equals(m.Function, "Average", StringComparison.OrdinalIgnoreCase)
			|| string.Equals(m.Function, "Avg", StringComparison.OrdinalIgnoreCase)
		);

		const string internalWeightKey = "__bucket_weight__";

		bool EnsureHiddenMetric(string key, PropertyInfo? prop, string fn)
		{
			if (standardMetrics.Any(sm => string.Equals(sm.Metric.Key, key, StringComparison.OrdinalIgnoreCase)))
				return true;
			if (standardMetrics.Count >= 8)
				return false;

			standardMetrics.Add(
				(
					new FlatMetricColumn
					{
						Key = key,
						Field = prop?.Name ?? "",
						Function = fn,
						Label = "",
					},
					prop,
					fn
				)
			);
			return true;
		}

		if (hasAverageMetric)
			EnsureHiddenMetric(internalWeightKey, null, "count");

		var rollupPlans = PlanSummaryRollups(
			aggregationConfig,
			props,
			distinctGroupProps,
			dateGrains,
			internalWeightKey,
			EnsureHiddenMetric
		);

		var mergedBuckets = new Dictionary<string, SqlMultiMetricCell>(StringComparer.OrdinalIgnoreCase);

		if (standardMetrics.Count > 0)
		{
			var multiCells = await ExecuteSqlMultiMetricGroupByAsync(
				query,
				distinctGroupProps,
				dateGrains,
				standardMetrics,
				cancellationToken
			);

			foreach (var cell in multiCells)
			{
				string bKey = BuildCompositeKey(distinctGroupProps, cell.Dimensions);
				if (!mergedBuckets.TryGetValue(bKey, out var target))
				{
					target = new SqlMultiMetricCell();
					foreach (var kv in cell.Dimensions)
						target.Dimensions[kv.Key] = kv.Value;
					mergedBuckets[bKey] = target;
				}
				foreach (var kv in cell.Values)
					target.Values[kv.Key] = kv.Value;
			}
		}

		foreach (var (m, mProp, fn) in distinctMetrics)
		{
			var singleCells = await ExecuteSqlMatrixGroupByAsync(query, distinctGroupProps, dateGrains, mProp, fn, cancellationToken);
			foreach (var cell in singleCells)
			{
				string bKey = BuildCompositeKey(distinctGroupProps, cell.Dimensions);
				if (!mergedBuckets.TryGetValue(bKey, out var target))
				{
					target = new SqlMultiMetricCell();
					foreach (var kv in cell.Dimensions)
						target.Dimensions[kv.Key] = kv.Value;
					mergedBuckets[bKey] = target;
				}
				target.Values[m.Key] = cell.Value;
			}
		}

		var allBuckets = mergedBuckets.Values.ToList();

		var summaryAggregations = await ResolveSummaryAggregationsAsync(
			query,
			props,
			aggregationConfig,
			rollupPlans,
			allBuckets,
			internalWeightKey,
			cancellationToken
		);

		// 6. Extract Axis Values
		var axisProxyCells = allBuckets
			.Select(b =>
			{
				var c = new SqlMatrixCell();
				foreach (var kv in b.Dimensions)
					c.Dimensions[kv.Key] = kv.Value;
				return c;
			})
			.ToList();

		var categories = GetAxisValuesFromCells(
			axisProxyCells,
			primaryColGroup.Field,
			primaryColGroup.ExpectedValues,
			primaryColGroup.SortByField,
			primaryColGroup.SortDirection
		);

		var subCategories =
			subColGroup != null
				? GetAxisValuesFromCells(
					axisProxyCells,
					subColGroup.Field,
					subColGroup.ExpectedValues,
					subColGroup.SortByField,
					subColGroup.SortDirection
				)
				: new List<MatrixAxisValue>();

		// 7. Build Column Header Hierarchy & Leaf Keys
		var columnHeaders = new List<MatrixColumnHeaderNode>();
		var leafKeys = new List<string>();
		string subTotalLabel = string.IsNullOrWhiteSpace(matrixConfig.ColumnSubTotalLabel)
			? "Total"
			: matrixConfig.ColumnSubTotalLabel.Trim();

		foreach (var cat in categories)
		{
			var catNode = new MatrixColumnHeaderNode { Key = cat.Value, Label = cat.Label };

			if (subColGroup != null)
			{
				foreach (var sub in subCategories)
				{
					if (isMultiMetric)
					{
						var subNode = new MatrixColumnHeaderNode
						{
							Key = $"{cat.Value}__{sub.Value}",
							Label = sub.Label,
							ColSpan = metrics.Count,
						};
						foreach (var m in metrics)
						{
							string leafKey = $"{cat.Value}__{sub.Value}__{m.Key}";
							subNode.Children.Add(
								new MatrixColumnHeaderNode
								{
									Key = leafKey,
									Label = string.IsNullOrWhiteSpace(m.Label) ? m.Field : m.Label,
									ColSpan = 1,
								}
							);
							leafKeys.Add(leafKey);
						}
						catNode.Children.Add(subNode);
					}
					else
					{
						string cellKey = $"{cat.Value}__{sub.Value}";
						catNode.Children.Add(
							new MatrixColumnHeaderNode
							{
								Key = cellKey,
								Label = sub.Label,
								ColSpan = 1,
							}
						);
						leafKeys.Add(cellKey);
					}
				}

				if (matrixConfig.ShowColumnSubTotals)
				{
					if (isMultiMetric)
					{
						var totalSubNode = new MatrixColumnHeaderNode
						{
							Key = $"{cat.Value}__Total",
							Label = subTotalLabel,
							ColSpan = metrics.Count,
						};
						foreach (var m in metrics)
						{
							string totalLeafKey = $"{cat.Value}__Total__{m.Key}";
							totalSubNode.Children.Add(
								new MatrixColumnHeaderNode
								{
									Key = totalLeafKey,
									Label = string.IsNullOrWhiteSpace(m.Label) ? m.Field : m.Label,
									ColSpan = 1,
								}
							);
							leafKeys.Add(totalLeafKey);
						}
						catNode.Children.Add(totalSubNode);
					}
					else
					{
						string totalKey = $"{cat.Value}__Total";
						catNode.Children.Add(
							new MatrixColumnHeaderNode
							{
								Key = totalKey,
								Label = subTotalLabel,
								ColSpan = 1,
							}
						);
						leafKeys.Add(totalKey);
					}
				}

				catNode.ColSpan = catNode.Children.Sum(c => Math.Max(1, c.ColSpan));
			}
			else if (isMultiMetric)
			{
				foreach (var m in metrics)
				{
					string leafKey = $"{cat.Value}__{m.Key}";
					catNode.Children.Add(
						new MatrixColumnHeaderNode
						{
							Key = leafKey,
							Label = string.IsNullOrWhiteSpace(m.Label) ? m.Field : m.Label,
							ColSpan = 1,
						}
					);
					leafKeys.Add(leafKey);
				}
				catNode.ColSpan = metrics.Count;
			}
			else
			{
				leafKeys.Add(cat.Value);
			}

			columnHeaders.Add(catNode);
		}

		// 8. Order Buckets by RowGroups
		IEnumerable<SqlMultiMetricCell> orderedBuckets = allBuckets;
		IOrderedEnumerable<SqlMultiMetricCell>? tempOrdered = null;

		foreach (var rg in matrixConfig.RowGroups)
		{
			string sortField = !string.IsNullOrWhiteSpace(rg.SortByField) ? rg.SortByField : rg.Field;
			bool desc = string.Equals(rg.SortDirection, "desc", StringComparison.OrdinalIgnoreCase);

			tempOrdered =
				tempOrdered == null
					? (
						desc
							? orderedBuckets.OrderByDescending(c => c.Dimensions[sortField])
							: orderedBuckets.OrderBy(c => c.Dimensions[sortField])
					)
					: (
						desc ? tempOrdered.ThenByDescending(c => c.Dimensions[sortField]) : tempOrdered.ThenBy(c => c.Dimensions[sortField])
					);
		}

		if (tempOrdered != null)
			orderedBuckets = tempOrdered;

		// 9. Index Buckets for O(1) Matrix Lookup
		var orderedList = orderedBuckets.ToList();
		var rowOrder = new List<string>();
		var rowDimensionsMap = new Dictionary<string, Dictionary<string, object?>>(StringComparer.OrdinalIgnoreCase);
		var cellLookup = new Dictionary<(string RowKey, string Cat, string Sub, string MetricKey), (decimal Value, decimal Weight)>();

		foreach (var bucket in orderedList)
		{
			string rowKey = string.Join("||", matrixConfig.RowGroups.Select(rg => NormalizeDimensionLabel(bucket.Dimensions[rg.Field])));
			if (!rowDimensionsMap.ContainsKey(rowKey))
			{
				rowOrder.Add(rowKey);
				var dims = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
				foreach (var rg in matrixConfig.RowGroups)
					dims[rg.Field] = NormalizeDimensionLabel(bucket.Dimensions[rg.Field]);
				rowDimensionsMap[rowKey] = dims;
			}

			string catVal = NormalizeDimensionLabel(bucket.Dimensions.TryGetValue(primaryColGroup.Field, out var cv) ? cv : null);
			string subVal =
				subColGroup != null
					? NormalizeDimensionLabel(bucket.Dimensions.TryGetValue(subColGroup.Field, out var sv) ? sv : null)
					: "";
			decimal weight = bucket.Values.TryGetValue(internalWeightKey, out var w) && w > 0 ? w : 1m;

			foreach (var m in baseMetrics)
			{
				decimal val = bucket.Values.TryGetValue(m.Key, out var mv) ? mv : 0m;
				var tupleKey = (rowKey.ToUpperInvariant(), catVal.ToUpperInvariant(), subVal.ToUpperInvariant(), m.Key.ToUpperInvariant());

				if (cellLookup.TryGetValue(tupleKey, out var existing))
					cellLookup[tupleKey] = CombineMetricValues(existing.Value, existing.Weight, val, weight, m.Function);
				else
					cellLookup[tupleKey] = (val, weight);
			}
		}

		// 10. Assemble Rows & Totals
		var allOutputRows = new List<MatrixRowResult>(rowOrder.Count);
		var columnGrandTotals = leafKeys.ToDictionary(k => k, _ => 0m, StringComparer.OrdinalIgnoreCase);
		var columnGrandWeights = leafKeys.ToDictionary(k => k, _ => 0m, StringComparer.OrdinalIgnoreCase);
		var subCategoryGrandTotals = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
		var subCategoryGrandWeights = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);

		foreach (var rowKey in rowOrder)
		{
			string normRowKey = rowKey.ToUpperInvariant();
			var rowResult = new MatrixRowResult();

			foreach (var kvp in rowDimensionsMap[rowKey])
				rowResult.RowDimensions[kvp.Key] = kvp.Value;

			foreach (var key in leafKeys)
				rowResult.Cells[key] = 0m;

			foreach (var m in baseMetrics)
			{
				string normM = m.Key.ToUpperInvariant();
				decimal rowGrandVal = 0m;
				decimal rowGrandWeight = 0m;

				foreach (var cat in categories)
				{
					string normCat = cat.Value.ToUpperInvariant();
					decimal catVal = 0m;
					decimal catWeight = 0m;

					if (subColGroup != null)
					{
						foreach (var sub in subCategories)
						{
							cellLookup.TryGetValue((normRowKey, normCat, sub.Value.ToUpperInvariant(), normM), out var entry);

							string cellKey = isMultiMetric ? $"{cat.Value}__{sub.Value}__{m.Key}" : $"{cat.Value}__{sub.Value}";

							rowResult.Cells[cellKey] = entry.Value;

							(columnGrandTotals[cellKey], columnGrandWeights[cellKey]) = CombineMetricValues(
								columnGrandTotals[cellKey],
								columnGrandWeights[cellKey],
								entry.Value,
								entry.Weight,
								m.Function
							);

							(catVal, catWeight) = CombineMetricValues(catVal, catWeight, entry.Value, entry.Weight, m.Function);

							string subTotalKey = isMultiMetric ? $"{sub.Value}__{m.Key}" : sub.Value;
							rowResult.RowGrandTotals.TryAdd(subTotalKey, 0m);
							rowResult.RowGrandTotals[subTotalKey] = CombineMetricValues(
								rowResult.RowGrandTotals[subTotalKey],
								1m,
								entry.Value,
								entry.Weight,
								m.Function
							).Value;

							subCategoryGrandTotals.TryAdd(subTotalKey, 0m);
							subCategoryGrandWeights.TryAdd(subTotalKey, 0m);
							(subCategoryGrandTotals[subTotalKey], subCategoryGrandWeights[subTotalKey]) = CombineMetricValues(
								subCategoryGrandTotals[subTotalKey],
								subCategoryGrandWeights[subTotalKey],
								entry.Value,
								entry.Weight,
								m.Function
							);
						}

						if (matrixConfig.ShowColumnSubTotals)
						{
							string totalKey = isMultiMetric ? $"{cat.Value}__Total__{m.Key}" : $"{cat.Value}__Total";

							rowResult.Cells[totalKey] = catVal;
							(columnGrandTotals[totalKey], columnGrandWeights[totalKey]) = CombineMetricValues(
								columnGrandTotals[totalKey],
								columnGrandWeights[totalKey],
								catVal,
								catWeight,
								m.Function
							);
						}
					}
					else
					{
						cellLookup.TryGetValue((normRowKey, normCat, "", normM), out var entry);
						catVal = entry.Value;
						catWeight = entry.Weight;

						string cellKey = isMultiMetric ? $"{cat.Value}__{m.Key}" : cat.Value;
						rowResult.Cells[cellKey] = catVal;
						(columnGrandTotals[cellKey], columnGrandWeights[cellKey]) = CombineMetricValues(
							columnGrandTotals[cellKey],
							columnGrandWeights[cellKey],
							catVal,
							catWeight,
							m.Function
						);
					}

					(rowGrandVal, rowGrandWeight) = CombineMetricValues(rowGrandVal, rowGrandWeight, catVal, catWeight, m.Function);
				}

				string rowGrandKey = isMultiMetric ? $"Total__{m.Key}" : "Total";
				rowResult.RowGrandTotals[rowGrandKey] = rowGrandVal;

				string colGrandKey = isMultiMetric ? $"GrandTotal__{m.Key}" : "GrandTotal";
				columnGrandTotals.TryAdd(colGrandKey, 0m);
				columnGrandWeights.TryAdd(colGrandKey, 0m);
				(columnGrandTotals[colGrandKey], columnGrandWeights[colGrandKey]) = CombineMetricValues(
					columnGrandTotals[colGrandKey],
					columnGrandWeights[colGrandKey],
					rowGrandVal,
					rowGrandWeight,
					m.Function
				);
			}

			allOutputRows.Add(rowResult);
		}

		// 10b. Evaluate post-aggregation Formula metrics across cells, subtotals, and grand totals
		if (matrixFormulaMetrics.Count > 0)
		{
			var baseKeys = baseMetrics.Select(m => m.Key).ToList();
			var leafPrefixes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

			if (isMultiMetric)
			{
				foreach (var lk in leafKeys)
				{
					int idx = lk.LastIndexOf("__", StringComparison.Ordinal);
					if (idx > 0)
						leafPrefixes.Add(lk[..idx]);
				}
			}

			foreach (var row in allOutputRows)
			{
				if (isMultiMetric)
				{
					foreach (var prefix in leafPrefixes)
					{
						var ctx = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
						foreach (var bk in baseKeys)
						{
							if (row.Cells.TryGetValue($"{prefix}__{bk}", out decimal v))
								ctx[bk] = v;
						}
						foreach (var (fm, eval) in matrixFormulaMetrics)
						{
							decimal computed = Math.Round(eval(ctx), 4);
							ctx[fm.Key] = computed;
							row.Cells[$"{prefix}__{fm.Key}"] = computed;
						}
					}

					if (subColGroup != null)
					{
						foreach (var sub in subCategories)
						{
							var subRowCtx = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
							foreach (var bk in baseKeys)
							{
								if (row.RowGrandTotals.TryGetValue($"{sub.Value}__{bk}", out decimal v))
									subRowCtx[bk] = v;
							}
							foreach (var (fm, eval) in matrixFormulaMetrics)
							{
								decimal computed = Math.Round(eval(subRowCtx), 4);
								subRowCtx[fm.Key] = computed;
								row.RowGrandTotals[$"{sub.Value}__{fm.Key}"] = computed;
							}
						}
					}

					var rowGrandCtx = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
					foreach (var bk in baseKeys)
					{
						if (row.RowGrandTotals.TryGetValue($"Total__{bk}", out decimal v))
							rowGrandCtx[bk] = v;
					}
					foreach (var (fm, eval) in matrixFormulaMetrics)
					{
						decimal computed = Math.Round(eval(rowGrandCtx), 4);
						rowGrandCtx[fm.Key] = computed;
						row.RowGrandTotals[$"Total__{fm.Key}"] = computed;
					}
				}
				else
				{
					foreach (var lk in leafKeys)
					{
						var ctx = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
						foreach (var (fm, eval) in matrixFormulaMetrics)
						{
							decimal computed = Math.Round(eval(ctx), 4);
							ctx[fm.Key] = computed;
							row.Cells[lk] = computed;
						}
					}
				}
			}

			if (isMultiMetric)
			{
				foreach (var prefix in leafPrefixes.Append("GrandTotal"))
				{
					var colCtx = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
					foreach (var bk in baseKeys)
					{
						if (columnGrandTotals.TryGetValue($"{prefix}__{bk}", out decimal v))
							colCtx[bk] = v;
					}
					foreach (var (fm, eval) in matrixFormulaMetrics)
					{
						decimal computed = Math.Round(eval(colCtx), 4);
						colCtx[fm.Key] = computed;
						columnGrandTotals[$"{prefix}__{fm.Key}"] = computed;
					}
				}

				if (subColGroup != null)
				{
					foreach (var sub in subCategories)
					{
						var subColCtx = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
						foreach (var bk in baseKeys)
						{
							if (subCategoryGrandTotals.TryGetValue($"{sub.Value}__{bk}", out decimal v))
								subColCtx[bk] = v;
						}
						foreach (var (fm, eval) in matrixFormulaMetrics)
						{
							decimal computed = Math.Round(eval(subColCtx), 4);
							subColCtx[fm.Key] = computed;
							subCategoryGrandTotals[$"{sub.Value}__{fm.Key}"] = computed;
						}
					}
				}
			}
		}

		// 10c. Apply post-aggregation Window / Table calculations (% of Column/Row/Grand Total, Running Total)
		ApplyMatrixWindowCalculations(allOutputRows, leafKeys, columnGrandTotals, metrics, isMultiMetric);

		int totalCount = allOutputRows.Count;
		int pageSize = (queryOptions?.PageSize is > 0) ? queryOptions.PageSize : (tableConfig.PageSize > 0 ? tableConfig.PageSize : 10);
		int page = (queryOptions?.PageNo is > 0) ? queryOptions.PageNo : 1;
		int totalPages = tableConfig.ShowPagination ? Math.Max(1, (int)Math.Ceiling(totalCount / (double)pageSize)) : 1;

		if (page > totalPages)
			page = totalPages;

		var pagedRows = tableConfig.ShowPagination ? allOutputRows.Skip((page - 1) * pageSize).Take(pageSize).ToList() : allOutputRows;

		return new MatrixReportOutputResult
		{
			ReportKey = reportKey,
			ReportName = reportName,
			ColumnHeaders = columnHeaders,
			LeafColumnKeys = leafKeys,
			Rows = pagedRows,
			ColumnGrandTotals = columnGrandTotals,
			SubCategoryGrandTotals = subCategoryGrandTotals,
			Aggregations = summaryAggregations,
			Page = page,
			PageSize = pageSize,
			TotalCount = totalCount,
			TotalPages = totalPages,
		};
	}

	// =========================================================================
	// Window / Table Calculations (Flat & Matrix)
	// =========================================================================
	private static void ApplyFlatWindowCalculations(List<Dictionary<string, object?>> orderedRows, IReadOnlyList<FlatMetricColumn> metrics)
	{
		if (orderedRows.Count == 0)
			return;

		foreach (var m in metrics)
		{
			string mode = (m.ShowValueAs ?? string.Empty).Trim().ToLowerInvariant();
			if (string.IsNullOrEmpty(mode) || mode == "none")
				continue;

			if (mode == "percentofgrandtotal")
			{
				decimal grandTotal = orderedRows.Sum(r => r.TryGetValue(m.Key, out var v) && v is decimal d ? d : 0m);
				foreach (var r in orderedRows)
				{
					decimal cur = r.TryGetValue(m.Key, out var v) && v is decimal d ? d : 0m;
					r[m.Key] = grandTotal == 0m ? 0m : Math.Round((cur / grandTotal) * 100m, 2);
				}
			}
			else if (mode == "runningtotal")
			{
				decimal running = 0m;
				foreach (var r in orderedRows)
				{
					decimal cur = r.TryGetValue(m.Key, out var v) && v is decimal d ? d : 0m;
					running += cur;
					r[m.Key] = running;
				}
			}
		}
	}

	private static void ApplyMatrixWindowCalculations(
		List<MatrixRowResult> allOutputRows,
		IReadOnlyList<string> leafKeys,
		Dictionary<string, decimal> columnGrandTotals,
		IReadOnlyList<MatrixMetricConfiguration> metrics,
		bool isMultiMetric
	)
	{
		if (allOutputRows.Count == 0)
			return;

		foreach (var m in metrics)
		{
			string mode = (m.ShowValueAs ?? string.Empty).Trim().ToLowerInvariant();
			if (string.IsNullOrEmpty(mode) || mode == "none")
				continue;

			var matchingLeafKeys = isMultiMetric
				? leafKeys.Where(k => k.EndsWith($"__{m.Key}", StringComparison.OrdinalIgnoreCase)).ToList()
				: leafKeys.ToList();

			string rowGrandKey = isMultiMetric ? $"Total__{m.Key}" : "Total";
			string colGrandKey = isMultiMetric ? $"GrandTotal__{m.Key}" : "GrandTotal";
			decimal overallGrand = columnGrandTotals.TryGetValue(colGrandKey, out var og) ? og : 0m;

			if (mode == "runningtotal")
			{
				foreach (var lk in matchingLeafKeys)
				{
					decimal running = 0m;
					foreach (var row in allOutputRows)
					{
						decimal cur = row.Cells.TryGetValue(lk, out var v) ? v : 0m;
						running += cur;
						row.Cells[lk] = running;
					}
				}
				continue;
			}

			foreach (var row in allOutputRows)
			{
				decimal rowTotal = row.RowGrandTotals.TryGetValue(rowGrandKey, out var rt) ? rt : 0m;

				foreach (var lk in matchingLeafKeys)
				{
					decimal cur = row.Cells.TryGetValue(lk, out var v) ? v : 0m;
					decimal denom = mode switch
					{
						"percentofrowtotal" => rowTotal,
						"percentofgrandtotal" => overallGrand,
						_ => columnGrandTotals.TryGetValue(lk, out var ct) ? ct : 0m, // percentofcolumntotal
					};
					row.Cells[lk] = denom == 0m ? 0m : Math.Round((cur / denom) * 100m, 2);
				}

				if (mode == "percentofgrandtotal")
					row.RowGrandTotals[rowGrandKey] = overallGrand == 0m ? 0m : Math.Round((rowTotal / overallGrand) * 100m, 2);
				else if (mode == "percentofrowtotal")
					row.RowGrandTotals[rowGrandKey] = rowTotal == 0m ? 0m : 100m;
			}

			foreach (var lk in matchingLeafKeys)
			{
				decimal colSum = columnGrandTotals.TryGetValue(lk, out var cs) ? cs : 0m;
				if (mode == "percentofcolumntotal")
					columnGrandTotals[lk] = colSum == 0m ? 0m : 100m;
				else if (mode == "percentofgrandtotal")
					columnGrandTotals[lk] = overallGrand == 0m ? 0m : Math.Round((colSum / overallGrand) * 100m, 2);
			}
		}
	}

	private static (decimal Value, decimal Weight) CombineMetricValues(
		decimal accVal,
		decimal accWeight,
		decimal newVal,
		decimal newWeight,
		string? function
	)
	{
		if (newWeight <= 0)
			return (accVal, accWeight);
		if (accWeight <= 0)
			return (newVal, newWeight);

		string fn = (function ?? "Sum").Trim().ToLowerInvariant();
		return fn switch
		{
			"average" or "avg" => (
				Math.Round(((accVal * accWeight) + (newVal * newWeight)) / (accWeight + newWeight), 4),
				accWeight + newWeight
			),
			"min" => (Math.Min(accVal, newVal), accWeight + newWeight),
			"max" => (Math.Max(accVal, newVal), accWeight + newWeight),
			_ => (accVal + newVal, accWeight + newWeight),
		};
	}

	// =========================================================================
	// Date Bucketing & Single-Metric SQL Multi-Column GroupBy Builder
	// =========================================================================
	private static bool HasDateGrain(PropertyInfo prop, Dictionary<string, string>? dateGrains)
	{
		if (dateGrains == null || !dateGrains.TryGetValue(prop.Name, out var grain))
			return false;
		string g = (grain ?? string.Empty).Trim().ToLowerInvariant();
		return !string.IsNullOrEmpty(g) && g != "none" && (prop.PropertyType == typeof(DateTime?) || prop.PropertyType == typeof(DateTime));
	}

	private static Expression BuildGroupKeyExpression(ParameterExpression xParam, PropertyInfo prop, Dictionary<string, string>? dateGrains)
	{
		Expression member = Expression.Property(xParam, prop);
		if (!HasDateGrain(prop, dateGrains))
			return member;

		string grain = dateGrains![prop.Name].Trim().ToLowerInvariant();
		bool isNullable = prop.PropertyType == typeof(DateTime?);
		Expression dtVal = isNullable ? Expression.Property(member, "Value") : member;

		var yearStr = Expression.Call(Expression.Property(dtVal, nameof(DateTime.Year)), nameof(int.ToString), Type.EmptyTypes);
		var monthInt = Expression.Property(dtVal, nameof(DateTime.Month));
		var dayInt = Expression.Property(dtVal, nameof(DateTime.Day));

		var concat2 = typeof(string).GetMethod(nameof(string.Concat), new[] { typeof(string), typeof(string) })!;
		var concat3 = typeof(string).GetMethod(nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string) })!;

		Expression Pad2(Expression intExpr)
		{
			var toStr = Expression.Call(intExpr, nameof(int.ToString), Type.EmptyTypes);
			return Expression.Condition(
				Expression.LessThan(intExpr, Expression.Constant(10)),
				Expression.Call(null, concat2, Expression.Constant("0"), toStr),
				toStr
			);
		}

		Expression bucketExpr = grain switch
		{
			"year" => yearStr,
			"quarter" => Expression.Call(
				null,
				concat3,
				yearStr,
				Expression.Constant("-Q"),
				Expression.Call(
					Expression.Add(
						Expression.Divide(Expression.Subtract(monthInt, Expression.Constant(1)), Expression.Constant(3)),
						Expression.Constant(1)
					),
					nameof(int.ToString),
					Type.EmptyTypes
				)
			),
			"day" => Expression.Call(
				null,
				concat3,
				Expression.Call(null, concat3, yearStr, Expression.Constant("-"), Pad2(monthInt)),
				Expression.Constant("-"),
				Pad2(dayInt)
			),
			_ => Expression.Call(null, concat3, yearStr, Expression.Constant("-"), Pad2(monthInt)),
		};

		if (!isNullable)
			return bucketExpr;

		return Expression.Condition(Expression.Property(member, "HasValue"), bucketExpr, Expression.Constant("Unknown", typeof(string)));
	}

	private static async Task<List<SqlMatrixCell>> ExecuteSqlMatrixGroupByAsync<TFact>(
		IQueryable<TFact> query,
		List<PropertyInfo> groupProps,
		Dictionary<string, string>? dateGrains,
		PropertyInfo? metricProp,
		string fn,
		CancellationToken ct
	)
	{
		var typeArgs = new Type[9];
		typeArgs[0] = typeof(TFact);
		for (int i = 0; i < 8; i++)
		{
			if (i < groupProps.Count)
				typeArgs[i + 1] = HasDateGrain(groupProps[i], dateGrains) ? typeof(string) : groupProps[i].PropertyType;
			else
				typeArgs[i + 1] = typeof(int);
		}

		string cacheKey = string.Join("|", typeArgs.Select(t => t.FullName));
		var method = SingleMetricMethodCache.GetOrAdd(
			cacheKey,
			_ =>
				typeof(MatrixReportEngine)
					.GetMethod(nameof(ExecuteSqlMatrixGroupByTypedAsync), BindingFlags.NonPublic | BindingFlags.Static)!
					.MakeGenericMethod(typeArgs)
		);

		var task = (Task<List<SqlMatrixCell>>)method.Invoke(null, [query, groupProps, dateGrains, metricProp, fn, ct])!;
		return await task;
	}

	private static async Task<List<SqlMatrixCell>> ExecuteSqlMatrixGroupByTypedAsync<TFact, T0, T1, T2, T3, T4, T5, T6, T7>(
		IQueryable<TFact> query,
		List<PropertyInfo> groupProps,
		Dictionary<string, string>? dateGrains,
		PropertyInfo? metricProp,
		string fn,
		CancellationToken ct
	)
	{
		var xParam = Expression.Parameter(typeof(TFact), "x");
		var keyType = typeof(SqlMatrixKey<T0, T1, T2, T3, T4, T5, T6, T7>);

		var bindings = new List<MemberBinding>(groupProps.Count);
		for (int i = 0; i < groupProps.Count; i++)
		{
			var keyProp = keyType.GetProperty($"K{i}")!;
			bindings.Add(Expression.Bind(keyProp, BuildGroupKeyExpression(xParam, groupProps[i], dateGrains)));
		}

		var keyInit = Expression.MemberInit(Expression.New(keyType), bindings);
		var keySelector = Expression.Lambda<Func<TFact, SqlMatrixKey<T0, T1, T2, T3, T4, T5, T6, T7>>>(keyInit, xParam);

		var grouped = query.GroupBy(keySelector);
		var gParam = Expression.Parameter(typeof(IGrouping<SqlMatrixKey<T0, T1, T2, T3, T4, T5, T6, T7>, TFact>), "g");

		var valueExpr = SqlQueryEngine.BuildGroupingAggregateExpression<TFact, SqlMatrixKey<T0, T1, T2, T3, T4, T5, T6, T7>>(
			gParam,
			metricProp,
			fn
		);

		var rowType = typeof(SqlMatrixRow<T0, T1, T2, T3, T4, T5, T6, T7>);
		var rowInit = Expression.MemberInit(
			Expression.New(rowType),
			Expression.Bind(rowType.GetProperty("Key")!, Expression.Property(gParam, nameof(IGrouping<int, TFact>.Key))),
			Expression.Bind(rowType.GetProperty("Value")!, valueExpr)
		);

		var selectLambda = Expression.Lambda<
			Func<IGrouping<SqlMatrixKey<T0, T1, T2, T3, T4, T5, T6, T7>, TFact>, SqlMatrixRow<T0, T1, T2, T3, T4, T5, T6, T7>>
		>(rowInit, gParam);

		var rawResults = await grouped.Select(selectLambda).ToListSmartAsync(ct);

		var keyGetters = new Func<object, object?>[groupProps.Count];
		for (int i = 0; i < groupProps.Count; i++)
			keyGetters[i] = GetCompiledGetter(keyType.GetProperty($"K{i}")!);

		return rawResults
			.Select(r =>
			{
				var cell = new SqlMatrixCell { Value = r.Value };
				for (int i = 0; i < groupProps.Count; i++)
					cell.Dimensions[groupProps[i].Name] = keyGetters[i](r.Key);
				return cell;
			})
			.ToList();
	}

	// =========================================================================
	// Multi-Metric Coalesced SQL GroupBy (Up to 8 Dimensions x 8 Metrics in 1 Query)
	// =========================================================================
	private static async Task<List<SqlMultiMetricCell>> ExecuteSqlMultiMetricGroupByAsync<TFact>(
		IQueryable<TFact> query,
		List<PropertyInfo> groupProps,
		Dictionary<string, string>? dateGrains,
		List<(FlatMetricColumn Metric, PropertyInfo? Prop, string Fn)> metrics,
		CancellationToken ct
	)
	{
		var typeArgs = new Type[9];
		typeArgs[0] = typeof(TFact);
		for (int i = 0; i < 8; i++)
		{
			if (i < groupProps.Count)
				typeArgs[i + 1] = HasDateGrain(groupProps[i], dateGrains) ? typeof(string) : groupProps[i].PropertyType;
			else
				typeArgs[i + 1] = typeof(int);
		}

		string cacheKey = string.Join("|", typeArgs.Select(t => t.FullName));
		var method = MultiMetricMethodCache.GetOrAdd(
			cacheKey,
			_ =>
				typeof(MatrixReportEngine)
					.GetMethod(nameof(ExecuteSqlMultiMetricGroupByTypedAsync), BindingFlags.NonPublic | BindingFlags.Static)!
					.MakeGenericMethod(typeArgs)
		);

		var task = (Task<List<SqlMultiMetricCell>>)method.Invoke(null, [query, groupProps, dateGrains, metrics, ct])!;
		return await task;
	}

	private static async Task<List<SqlMultiMetricCell>> ExecuteSqlMultiMetricGroupByTypedAsync<TFact, T0, T1, T2, T3, T4, T5, T6, T7>(
		IQueryable<TFact> query,
		List<PropertyInfo> groupProps,
		Dictionary<string, string>? dateGrains,
		List<(FlatMetricColumn Metric, PropertyInfo? Prop, string Fn)> metrics,
		CancellationToken ct
	)
	{
		var xParam = Expression.Parameter(typeof(TFact), "x");
		var keyType = typeof(SqlMatrixKey<T0, T1, T2, T3, T4, T5, T6, T7>);

		var keyBindings = new List<MemberBinding>(groupProps.Count);
		for (int i = 0; i < groupProps.Count; i++)
		{
			var keyProp = keyType.GetProperty($"K{i}")!;
			keyBindings.Add(Expression.Bind(keyProp, BuildGroupKeyExpression(xParam, groupProps[i], dateGrains)));
		}

		var keyInit = Expression.MemberInit(Expression.New(keyType), keyBindings);
		var keySelector = Expression.Lambda<Func<TFact, SqlMatrixKey<T0, T1, T2, T3, T4, T5, T6, T7>>>(keyInit, xParam);

		var grouped = query.GroupBy(keySelector);
		var gParam = Expression.Parameter(typeof(IGrouping<SqlMatrixKey<T0, T1, T2, T3, T4, T5, T6, T7>, TFact>), "g");

		var rowType = typeof(SqlMultiMetricRow<T0, T1, T2, T3, T4, T5, T6, T7>);
		var rowBindings = new List<MemberBinding>(metrics.Count + 1)
		{
			Expression.Bind(rowType.GetProperty("Key")!, Expression.Property(gParam, nameof(IGrouping<int, TFact>.Key))),
		};

		for (int m = 0; m < metrics.Count; m++)
		{
			var (_, metricProp, fn) = metrics[m];
			var valueExpr = SqlQueryEngine.BuildGroupingAggregateExpression<TFact, SqlMatrixKey<T0, T1, T2, T3, T4, T5, T6, T7>>(
				gParam,
				metricProp,
				fn
			);
			rowBindings.Add(Expression.Bind(rowType.GetProperty($"M{m}")!, valueExpr));
		}

		var rowInit = Expression.MemberInit(Expression.New(rowType), rowBindings);
		var selectLambda = Expression.Lambda<
			Func<IGrouping<SqlMatrixKey<T0, T1, T2, T3, T4, T5, T6, T7>, TFact>, SqlMultiMetricRow<T0, T1, T2, T3, T4, T5, T6, T7>>
		>(rowInit, gParam);

		var rawResults = await grouped.Select(selectLambda).ToListSmartAsync(ct);

		var keyGetters = new Func<object, object?>[groupProps.Count];
		for (int i = 0; i < groupProps.Count; i++)
			keyGetters[i] = GetCompiledGetter(keyType.GetProperty($"K{i}")!);

		var metricGetters = new Func<object, object?>[metrics.Count];
		for (int m = 0; m < metrics.Count; m++)
			metricGetters[m] = GetCompiledGetter(rowType.GetProperty($"M{m}")!);

		return rawResults
			.Select(r =>
			{
				var cell = new SqlMultiMetricCell();
				for (int i = 0; i < groupProps.Count; i++)
					cell.Dimensions[groupProps[i].Name] = keyGetters[i](r.Key);

				for (int m = 0; m < metrics.Count; m++)
					cell.Values[metrics[m].Metric.Key] = (decimal)(metricGetters[m](r) ?? 0m);

				return cell;
			})
			.ToList();
	}

	// =========================================================================
	// Required-slot analysis (feeds DynamicDatasetCompiler.BuildQuery projection pruning)
	// =========================================================================
	public static IReadOnlyCollection<string>? GetRequiredFieldNames(
		ReportTableConfiguration tableConfig,
		AggregationConfiguration? aggregationConfig,
		Dictionary<string, object?>? runtimeFilters,
		MatrixQueryOptions? queryOptions = null
	)
	{
		var fields = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

		void Add(string? name)
		{
			if (!string.IsNullOrWhiteSpace(name))
				fields.Add(name);
		}

		if (runtimeFilters != null)
		{
			foreach (var (key, value) in runtimeFilters)
			{
				if (value != null)
					Add(key);
			}
		}

		if (aggregationConfig?.Aggregations != null)
		{
			foreach (var agg in aggregationConfig.Aggregations)
			{
				if (string.IsNullOrWhiteSpace(agg.Formula))
					Add(agg.Field);
				if (agg.GroupBy is { Count: > 0 })
					Add(agg.GroupBy[0]);
			}
		}

		var matrix = tableConfig.Matrix;
		if (matrix != null)
		{
			foreach (var rg in matrix.RowGroups)
			{
				Add(rg.Field);
				Add(rg.SortByField);
			}

			foreach (var cg in matrix.ColumnGroups.Take(2))
			{
				Add(cg.Field);
				Add(cg.SortByField);
			}

			if (matrix.Metrics != null)
			{
				foreach (var m in matrix.Metrics.Where(m => string.IsNullOrWhiteSpace(m.Formula)))
					Add(m.Field);
			}

			return fields;
		}

		if (tableConfig.GroupBy == null || tableConfig.GroupBy.Count == 0)
			return null;

		foreach (var g in tableConfig.GroupBy)
			Add(g);

		if (tableConfig.MetricColumns != null)
		{
			foreach (var mc in tableConfig.MetricColumns.Where(mc => string.IsNullOrWhiteSpace(mc.Formula)))
				Add(mc.Field);
		}

		return fields;
	}

	// =========================================================================
	// Summary aggregation roll-up (zero extra round-trips for derivable aggregates)
	// =========================================================================
	private sealed class SummaryRollupPlan
	{
		public required string Key { get; init; }
		public required string Fn { get; init; }
		public PropertyInfo? GroupProp { get; init; }
		public string? ValueKey { get; init; }
		public string? SortDirection { get; init; }
		public int? Top { get; init; }
	}

	private static List<SummaryRollupPlan> PlanSummaryRollups(
		AggregationConfiguration? config,
		Dictionary<string, PropertyInfo> props,
		List<PropertyInfo> matrixDims,
		Dictionary<string, string>? dateGrains,
		string weightKey,
		Func<string, PropertyInfo?, string, bool> ensureHidden
	)
	{
		var plans = new List<SummaryRollupPlan>();
		if (config?.Aggregations == null)
			return plans;

		foreach (var agg in config.Aggregations)
		{
			if (string.IsNullOrWhiteSpace(agg.Key))
				continue;

			if (!string.IsNullOrWhiteSpace(agg.Formula) || string.Equals(agg.Function, "Formula", StringComparison.OrdinalIgnoreCase))
				continue;

			PropertyInfo? fieldProp = !string.IsNullOrWhiteSpace(agg.Field) && props.TryGetValue(agg.Field, out var fp) ? fp : null;
			string fn = (agg.Function ?? "Count").Trim().ToLowerInvariant();

			if (fn == "count" || fieldProp == null)
				fn = "count";

			if (fn is not ("count" or "sum" or "min" or "max" or "average"))
				continue;

			PropertyInfo? groupProp = null;
			if (agg.GroupBy is { Count: > 0 })
			{
				groupProp = matrixDims.FirstOrDefault(d => string.Equals(d.Name, agg.GroupBy[0], StringComparison.OrdinalIgnoreCase));
				// Skip roll-up if that matrix dimension was bucketed by a DateGrain (summary cards group by exact field)
				if (groupProp == null || HasDateGrain(groupProp, dateGrains))
					continue;
			}

			string? valueKey = null;
			bool registered;

			if (fn == "count")
			{
				registered = ensureHidden(weightKey, null, "count");
			}
			else
			{
				if (fieldProp!.PropertyType != typeof(decimal))
					continue;

				string hiddenFn = fn == "average" ? "sum" : fn;
				valueKey = $"__agg_{hiddenFn}_{fieldProp.Name}";
				registered = ensureHidden(valueKey, fieldProp, hiddenFn) && (fn != "average" || ensureHidden(weightKey, null, "count"));
			}

			if (!registered)
				continue;

			plans.Add(
				new SummaryRollupPlan
				{
					Key = agg.Key,
					Fn = fn,
					GroupProp = groupProp,
					ValueKey = valueKey,
					SortDirection = agg.SortDirection,
					Top = agg.Top,
				}
			);
		}

		return plans;
	}

	private static async Task<Dictionary<string, object?>> ResolveSummaryAggregationsAsync<TFact>(
		IQueryable<TFact> query,
		Dictionary<string, PropertyInfo> props,
		AggregationConfiguration? config,
		List<SummaryRollupPlan> plans,
		List<SqlMultiMetricCell> buckets,
		string weightKey,
		CancellationToken ct
	)
	{
		var results = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
		if (config?.Aggregations == null || config.Aggregations.Count == 0)
			return results;

		var rolled = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
		foreach (var plan in plans)
			rolled[plan.Key] = RollUpSummary(plan, buckets, weightKey);

		var planned = new HashSet<string>(plans.Select(p => p.Key), StringComparer.OrdinalIgnoreCase);
		bool anyRemaining = config.Aggregations.Any(a => !string.IsNullOrWhiteSpace(a.Key) && !planned.Contains(a.Key));

		var fallback = anyRemaining
			? await SqlQueryEngine.ExecuteSqlAggregationsAsync(query, props, config, ct, skipKeys: planned)
			: new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);

		foreach (var agg in config.Aggregations)
		{
			if (string.IsNullOrWhiteSpace(agg.Key))
				continue;

			if (rolled.TryGetValue(agg.Key, out var rv))
				results[agg.Key] = rv;
			else if (fallback.TryGetValue(agg.Key, out var fv))
				results[agg.Key] = fv;
		}

		// Re-evaluate scalar formula KPIs in case one referenced a rolled-up summary card
		var scalarCtx = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
		foreach (var kv in results)
		{
			if (kv.Value is decimal dec)
				scalarCtx[kv.Key] = dec;
		}

		foreach (var agg in config.Aggregations.Where(a => !string.IsNullOrWhiteSpace(a.Key) && !string.IsNullOrWhiteSpace(a.Formula)))
		{
			bool isStr =
				agg.Formula!.TrimStart().StartsWith("CONCAT(", StringComparison.OrdinalIgnoreCase)
				|| string.Equals(agg.FormatString, "Text", StringComparison.OrdinalIgnoreCase);
			if (isStr)
			{
				var evalStr = DatasetFormulaEngine.CompileStringMeasureEvaluator(agg.Formula!);
				results[agg.Key] = evalStr(results);
			}
			else
			{
				var eval = DatasetFormulaEngine.CompileMeasureEvaluator(agg.Formula!);
				decimal val = Math.Round(eval(scalarCtx), 4);
				scalarCtx[agg.Key] = val;
				results[agg.Key] = val;
			}
		}

		return results;
	}

	private static bool IsSubqueryAggregateException(Exception ex)
	{
		for (Exception? cur = ex; cur != null; cur = cur.InnerException)
		{
			if (cur is Microsoft.Data.SqlClient.SqlException sqlEx && sqlEx.Number == 130)
				return true;
			if (
				cur.Message.Contains(
					"Cannot perform an aggregate function on an expression containing an aggregate or a subquery",
					StringComparison.OrdinalIgnoreCase
				)
			)
				return true;
		}
		return false;
	}

	private static object RollUpSummary(SummaryRollupPlan plan, List<SqlMultiMetricCell> buckets, string weightKey)
	{
		static decimal V(SqlMultiMetricCell c, string? k) => k != null && c.Values.TryGetValue(k, out var v) ? v : 0m;

		decimal Aggregate(IReadOnlyCollection<SqlMultiMetricCell> cells)
		{
			if (cells.Count == 0)
				return 0m;

			switch (plan.Fn)
			{
				case "count":
					return cells.Sum(c => V(c, weightKey));
				case "sum":
					return cells.Sum(c => V(c, plan.ValueKey));
				case "min":
					return cells.Min(c => V(c, plan.ValueKey));
				case "max":
					return cells.Max(c => V(c, plan.ValueKey));
				case "average":
					decimal weight = cells.Sum(c => V(c, weightKey));
					return weight == 0m ? 0m : cells.Sum(c => V(c, plan.ValueKey)) / weight;
				default:
					return 0m;
			}
		}

		if (plan.GroupProp == null)
			return Aggregate(buckets);

		string dimName = plan.GroupProp.Name;

		var groups = buckets
			.GroupBy(
				b => b.Dimensions.TryGetValue(dimName, out var d) ? d?.ToString() ?? "Unknown" : "Unknown",
				StringComparer.OrdinalIgnoreCase
			)
			.Select(g => new { g.Key, Value = Aggregate(g.ToList()) });

		var sorted = string.Equals(plan.SortDirection, "asc", StringComparison.OrdinalIgnoreCase)
			? groups.OrderBy(x => x.Value)
			: groups.OrderByDescending(x => x.Value);

		var limited = plan.Top is > 0 ? sorted.Take(plan.Top.Value) : sorted;

		return limited.Select(x => new Dictionary<string, object?> { [dimName] = x.Key, ["value"] = x.Value }).ToList();
	}

	// =========================================================================
	// Helper Methods & DTOs
	// =========================================================================
	private static Func<object, object?> GetCompiledGetter(PropertyInfo prop)
	{
		return GetterCache.GetOrAdd(
			prop,
			p =>
			{
				var instanceParam = Expression.Parameter(typeof(object), "obj");
				var castInstance = Expression.Convert(instanceParam, p.DeclaringType!);
				var propAccess = Expression.Property(castInstance, p);
				var boxResult = Expression.Convert(propAccess, typeof(object));
				return Expression.Lambda<Func<object, object?>>(boxResult, instanceParam).Compile();
			}
		);
	}

	private static string BuildCompositeKey(List<PropertyInfo> groupProps, Dictionary<string, object?> dimensions) =>
		string.Join("||", groupProps.Select(gp => dimensions[gp.Name]?.ToString() ?? ""));

	private static List<MatrixAxisValue> GetAxisValuesFromCells(
		List<SqlMatrixCell> cells,
		string fieldName,
		List<MatrixExpectedValue>? expectedValues,
		string? sortByField = null,
		string? sortDirection = "asc"
	)
	{
		if (expectedValues != null && expectedValues.Count > 0)
		{
			return expectedValues
				.Select(ev => new MatrixAxisValue(ev.Value, string.IsNullOrWhiteSpace(ev.Label) ? ev.Value : ev.Label))
				.ToList();
		}

		string effectiveSortField = !string.IsNullOrWhiteSpace(sortByField) ? sortByField : fieldName;
		bool desc = string.Equals(sortDirection, "desc", StringComparison.OrdinalIgnoreCase);

		var distinctGroups = cells
			.Select(c => new
			{
				Value = NormalizeDimensionLabel(c.Dimensions.TryGetValue(fieldName, out var v) ? v : null),
				SortKey = c.Dimensions.TryGetValue(effectiveSortField, out var s) ? s : null,
			})
			.GroupBy(x => x.Value, StringComparer.OrdinalIgnoreCase)
			.Select(g => new { Value = g.First().Value, SortKey = g.Select(x => x.SortKey).FirstOrDefault(k => k != null) });

		var ordered = desc ? distinctGroups.OrderByDescending(x => x.SortKey) : distinctGroups.OrderBy(x => x.SortKey);

		return ordered.Select(x => new MatrixAxisValue(x.Value, x.Value)).ToList();
	}

	private static string NormalizeDimensionLabel(object? rawValue)
	{
		var str = rawValue?.ToString();
		return string.IsNullOrWhiteSpace(str) ? "Unknown" : str.Trim();
	}

	private sealed class SqlMatrixCell
	{
		public Dictionary<string, object?> Dimensions { get; } = new(StringComparer.OrdinalIgnoreCase);
		public decimal Value { get; set; }
	}

	private sealed class SqlMultiMetricCell
	{
		public Dictionary<string, object?> Dimensions { get; } = new(StringComparer.OrdinalIgnoreCase);
		public Dictionary<string, decimal> Values { get; } = new(StringComparer.OrdinalIgnoreCase);
	}

	public sealed class SqlMatrixKey<T0, T1, T2, T3, T4, T5, T6, T7>
	{
		public T0 K0 { get; set; } = default!;
		public T1 K1 { get; set; } = default!;
		public T2 K2 { get; set; } = default!;
		public T3 K3 { get; set; } = default!;
		public T4 K4 { get; set; } = default!;
		public T5 K5 { get; set; } = default!;
		public T6 K6 { get; set; } = default!;
		public T7 K7 { get; set; } = default!;
	}

	public sealed class SqlMatrixRow<T0, T1, T2, T3, T4, T5, T6, T7>
	{
		public SqlMatrixKey<T0, T1, T2, T3, T4, T5, T6, T7> Key { get; set; } = default!;
		public decimal Value { get; set; }
	}

	public sealed class SqlMultiMetricRow<T0, T1, T2, T3, T4, T5, T6, T7>
	{
		public SqlMatrixKey<T0, T1, T2, T3, T4, T5, T6, T7> Key { get; set; } = default!;
		public decimal M0 { get; set; }
		public decimal M1 { get; set; }
		public decimal M2 { get; set; }
		public decimal M3 { get; set; }
		public decimal M4 { get; set; }
		public decimal M5 { get; set; }
		public decimal M6 { get; set; }
		public decimal M7 { get; set; }
	}

	private sealed record MatrixAxisValue(string Value, string Label);
}
