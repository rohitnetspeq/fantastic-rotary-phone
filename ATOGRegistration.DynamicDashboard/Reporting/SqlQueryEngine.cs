using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using ATOGRegistration.DynamicDashboard.Contracts.DTOs.DynamicReport;

namespace ATOGRegistration.DynamicDashboard.Reporting;

internal static class SqlQueryEngine
{
	public static Dictionary<string, PropertyInfo> GetPropertyMap<TFact>()
	{
		return typeof(TFact)
			.GetProperties(BindingFlags.Public | BindingFlags.Instance)
			.ToDictionary(p => p.Name, p => p, StringComparer.OrdinalIgnoreCase);
	}

	public static PropertyInfo GetRequiredProperty(Dictionary<string, PropertyInfo> props, string name)
	{
		if (!props.TryGetValue(name, out var prop))
			throw new InvalidOperationException($"Field '{name}' does not exist on dataset '{typeof(PropertyInfo).Name}'.");
		return prop;
	}

	/// <summary>
	/// Translates runtime and preset filters into SQL WHERE clauses (supports single values and comma/array IN lists).
	/// </summary>
	public static IQueryable<TFact> ApplyFilters<TFact>(
		IQueryable<TFact> query,
		Dictionary<string, PropertyInfo> props,
		Dictionary<string, object?>? runtimeFilters
	)
		where TFact : class
	{
		if (runtimeFilters == null || runtimeFilters.Count == 0)
			return query;

		foreach (var (key, rawValue) in runtimeFilters)
		{
			if (rawValue == null || string.IsNullOrWhiteSpace(key))
				continue;

			if (!props.TryGetValue(key, out var prop))
				continue;

			// 1. Handle Range Filter Objects: { "from": "...", "to": "..." } or { "min": 10, "max": 50 }
			if (rawValue is JsonElement je && je.ValueKind == JsonValueKind.Object)
			{
				var lower = ReadRangeBound(je, "from", "min", "start");
				var upper = ReadRangeBound(je, "to", "max", "end");

				if (lower != null)
					query = ApplyRangeComparison(query, prop, lower, isLowerBound: true);

				if (upper != null)
					query = ApplyRangeComparison(query, prop, upper, isLowerBound: false);

				continue;
			}

			if (rawValue is IDictionary<string, object?> dict)
			{
				var lower = ReadDictRangeBound(dict, "from", "min", "start");
				var upper = ReadDictRangeBound(dict, "to", "max", "end");

				if (lower != null)
					query = ApplyRangeComparison(query, prop, lower, isLowerBound: true);

				if (upper != null)
					query = ApplyRangeComparison(query, prop, upper, isLowerBound: false);

				continue;
			}

			// 2. Existing Scalar Equality Filter
			string? strVal = rawValue is JsonElement scalarJe
				? (scalarJe.ValueKind == JsonValueKind.Null ? null : scalarJe.ToString())
				: rawValue.ToString();

			if (string.IsNullOrWhiteSpace(strVal))
				continue;

			var param = Expression.Parameter(typeof(TFact), "x");
			Expression member = Expression.Property(param, prop);
			if (string.Equals(strVal, "Unknown", StringComparison.OrdinalIgnoreCase))
			{
				if (!prop.PropertyType.IsValueType || Nullable.GetUnderlyingType(prop.PropertyType) != null)
				{
					var nullValue = Expression.Constant(null, prop.PropertyType);
					var isNull = Expression.Equal(member, nullValue);
					query = query.Where(Expression.Lambda<Func<TFact, bool>>(isNull, param));
				}
				else
				{
					query = query.Where(_ => false);
				}
				continue;
			}

			Type targetType = Nullable.GetUnderlyingType(prop.PropertyType) ?? prop.PropertyType;

			object? typedVal = ConvertScalarValue(strVal, targetType);
			if (typedVal == null)
				continue;

			Expression constant = ParameterizedValue(typedVal, prop.PropertyType);
			Expression equal = Expression.Equal(member, constant);
			query = query.Where(Expression.Lambda<Func<TFact, bool>>(equal, param));
		}

		return query;
	}

	/// <summary>
	/// Translates SearchTerm into an OR-combined SQL LIKE '%term%' across specified string fields.
	/// </summary>
	public static IQueryable<TFact> ApplySearch<TFact>(
		IQueryable<TFact> query,
		IEnumerable<PropertyInfo> searchableProps,
		string? searchTerm
	)
	{
		var term = searchTerm?.Trim();
		if (string.IsNullOrWhiteSpace(term))
			return query;

		var stringProps = searchableProps.Where(p => p.PropertyType == typeof(string)).Distinct().ToList();

		if (stringProps.Count == 0)
			return query;

		var param = Expression.Parameter(typeof(TFact), "x");
		var efFunctions = Expression.Property(null, typeof(EF), nameof(EF.Functions));
		var likeMethod = typeof(DbFunctionsExtensions).GetMethod(
			nameof(DbFunctionsExtensions.Like),
			[typeof(DbFunctions), typeof(string), typeof(string)]
		)!;

		var pattern = ParameterizedValue($"%{EscapeLikePattern(term)}%", typeof(string));
		Expression? combinedOr = null;

		foreach (var prop in stringProps)
		{
			var member = Expression.Property(param, prop);
			var notNull = Expression.NotEqual(member, Expression.Constant(null, typeof(string)));
			var likeCall = Expression.Call(null, likeMethod, efFunctions, member, pattern);
			var condition = Expression.AndAlso(notNull, likeCall);

			combinedOr = combinedOr == null ? condition : Expression.OrElse(combinedOr, condition);
		}

		if (combinedOr != null)
		{
			query = query.Where(Expression.Lambda<Func<TFact, bool>>(combinedOr, param));
		}

		return query;
	}

	/// <summary>
	/// Translates SortBy & SortDirection into SQL ORDER BY.
	/// </summary>
	public static IQueryable<TFact> ApplySorting<TFact>(
		IQueryable<TFact> query,
		Dictionary<string, PropertyInfo> props,
		string? sortBy,
		string? sortDirection
	)
	{
		if (string.IsNullOrWhiteSpace(sortBy) || !props.TryGetValue(sortBy, out var prop))
			return query;

		var param = Expression.Parameter(typeof(TFact), "x");
		var member = Expression.Property(param, prop);
		var lambda = Expression.Lambda(member, param);

		bool desc = string.Equals(sortDirection, "desc", StringComparison.OrdinalIgnoreCase);
		string methodName = desc ? nameof(Queryable.OrderByDescending) : nameof(Queryable.OrderBy);

		var call = Expression.Call(
			typeof(Queryable),
			methodName,
			[typeof(TFact), prop.PropertyType],
			query.Expression,
			Expression.Quote(lambda)
		);

		return query.Provider.CreateQuery<TFact>(call);
	}

	/// <summary>
	/// Executes all configured Summary Aggregations (Scalar & Grouped) directly in SQL Server.
	/// </summary>
	public static async Task<Dictionary<string, object?>> ExecuteSqlAggregationsAsync<TFact>(
		IQueryable<TFact> filteredQuery,
		Dictionary<string, PropertyInfo> props,
		AggregationConfiguration? aggregationConfig,
		CancellationToken ct,
		ISet<string>? skipKeys = null
	)
	{
		var results = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
		if (aggregationConfig?.Aggregations == null || aggregationConfig.Aggregations.Count == 0)
			return results;

		var formulaAggs = new List<ReportAggregationItem>();

		foreach (var agg in aggregationConfig.Aggregations)
		{
			if (string.IsNullOrWhiteSpace(agg.Key))
				continue;

			if (!string.IsNullOrWhiteSpace(agg.Formula) || string.Equals(agg.Function, "Formula", StringComparison.OrdinalIgnoreCase))
			{
				formulaAggs.Add(agg);
				continue;
			}

			if (skipKeys != null && skipKeys.Contains(agg.Key))
				continue;

			PropertyInfo? fieldProp = !string.IsNullOrWhiteSpace(agg.Field) && props.TryGetValue(agg.Field, out var p) ? p : null;
			string fn = (agg.Function ?? "Count").Trim().ToLowerInvariant();

			if (agg.GroupBy != null && agg.GroupBy.Count > 0)
			{
				string groupField = agg.GroupBy[0];
				if (!props.TryGetValue(groupField, out var groupProp))
					continue;

				var groupedItems = await ExecuteSingleSqlGroupedAggregationAsync(
					filteredQuery,
					groupProp,
					fieldProp,
					fn,
					agg.SortDirection,
					agg.Top,
					ct
				);

				results[agg.Key] = groupedItems;
				continue;
			}

			results[agg.Key] = await ExecuteSingleSqlScalarAggregationAsync(filteredQuery, fieldProp, fn, ct);
		}

		// Evaluate scalar KPI formula cards from computed scalar aggregations
		if (formulaAggs.Count > 0)
		{
			var scalarContext = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
			foreach (var kv in results)
			{
				if (kv.Value is decimal dec)
					scalarContext[kv.Key] = dec;
				else if (kv.Value is int i)
					scalarContext[kv.Key] = i;
				else if (kv.Value is long l)
					scalarContext[kv.Key] = l;
			}

			foreach (var fAgg in formulaAggs)
			{
				if (string.IsNullOrWhiteSpace(fAgg.Formula))
					continue;

				var eval = DatasetFormulaEngine.CompileMeasureEvaluator(fAgg.Formula);
				decimal val = Math.Round(eval(scalarContext), 4);
				scalarContext[fAgg.Key] = val;
				results[fAgg.Key] = val;
			}
		}

		return results;
	}

	private static async Task<decimal> ExecuteSingleSqlScalarAggregationAsync<TFact>(
		IQueryable<TFact> query,
		PropertyInfo? fieldProp,
		string fn,
		CancellationToken ct
	)
	{
		bool isAsyncProvider = query.Provider is Microsoft.EntityFrameworkCore.Query.IAsyncQueryProvider;

		if (fn == "count" || fieldProp == null)
		{
			return isAsyncProvider ? await query.CountAsync(ct) : query.Count();
		}

		var param = Expression.Parameter(typeof(TFact), "x");
		var member = Expression.Property(param, fieldProp);

		if (fn == "distinctcount")
		{
			var selector = Expression.Lambda(member, param);
			var selectCall = Expression.Call(
				typeof(Queryable),
				nameof(Queryable.Select),
				[typeof(TFact), fieldProp.PropertyType],
				query.Expression,
				Expression.Quote(selector)
			);

			var projectedQuery = query.Provider.CreateQuery(selectCall);
			var distinctCall = Expression.Call(
				typeof(Queryable),
				nameof(Queryable.Distinct),
				[fieldProp.PropertyType],
				projectedQuery.Expression
			);

			var distinctQuery = query.Provider.CreateQuery(distinctCall);

			if (isAsyncProvider)
			{
				var countMethod = typeof(EntityFrameworkQueryableExtensions)
					.GetMethods(BindingFlags.Public | BindingFlags.Static)
					.First(m => m.Name == nameof(EntityFrameworkQueryableExtensions.CountAsync) && m.GetParameters().Length == 2)
					.MakeGenericMethod(fieldProp.PropertyType);

				var countTask = (Task<int>)countMethod.Invoke(null, [distinctQuery, ct])!;
				return await countTask;
			}

			var syncCountMethod = typeof(Queryable)
				.GetMethods(BindingFlags.Public | BindingFlags.Static)
				.First(m => m.Name == nameof(Queryable.Count) && m.GetParameters().Length == 1)
				.MakeGenericMethod(fieldProp.PropertyType);

			return (int)syncCountMethod.Invoke(null, [distinctQuery])!;
		}

		// Numeric SQL Aggregates: SUM, AVG, MIN, MAX
		var decimalExpr = Expression.Convert(member, typeof(decimal));
		var decimalLambda = Expression.Lambda<Func<TFact, decimal>>(decimalExpr, param);

		if (fn is "average" or "min" or "max")
		{
			bool any = isAsyncProvider ? await query.AnyAsync(ct) : query.Any();
			if (!any)
				return 0m;
		}

		if (!isAsyncProvider)
		{
			var compiled = decimalLambda.Compile();
			return fn switch
			{
				"sum" => query.Sum(compiled),
				"average" => query.Average(compiled),
				"min" => query.Min(compiled),
				"max" => query.Max(compiled),
				_ => query.Count(),
			};
		}

		return fn switch
		{
			"sum" => await query.SumAsync(decimalLambda, ct),
			"average" => await query.AverageAsync(decimalLambda, ct),
			"min" => await query.MinAsync(decimalLambda, ct),
			"max" => await query.MaxAsync(decimalLambda, ct),
			_ => await query.CountAsync(ct),
		};
	}

	private static async Task<List<Dictionary<string, object?>>> ExecuteSingleSqlGroupedAggregationAsync<TFact>(
		IQueryable<TFact> query,
		PropertyInfo groupProp,
		PropertyInfo? fieldProp,
		string fn,
		string? sortDirection,
		int? top,
		CancellationToken ct
	)
	{
		// Build SQL: query.GroupBy(x => x.GroupProp).Select(g => new SqlBucket { Key = g.Key, Value = ... })
		var method = typeof(SqlQueryEngine)
			.GetMethod(nameof(ExecuteTypedGroupedSqlAsync), BindingFlags.NonPublic | BindingFlags.Static)!
			.MakeGenericMethod(typeof(TFact), groupProp.PropertyType);

		var task = (Task<List<Dictionary<string, object?>>>)method.Invoke(null, [query, groupProp, fieldProp, fn, sortDirection, top, ct])!;

		return await task;
	}

	private static async Task<List<Dictionary<string, object?>>> ExecuteTypedGroupedSqlAsync<TFact, TKey>(
		IQueryable<TFact> query,
		PropertyInfo groupProp,
		PropertyInfo? fieldProp,
		string fn,
		string? sortDirection,
		int? top,
		CancellationToken ct
	)
	{
		var xParam = Expression.Parameter(typeof(TFact), "x");
		var keySelector = Expression.Lambda<Func<TFact, TKey>>(Expression.Property(xParam, groupProp), xParam);

		var grouped = query.GroupBy(keySelector);
		var gParam = Expression.Parameter(typeof(IGrouping<TKey, TFact>), "g");

		Expression valueExpr = BuildGroupingAggregateExpression<TFact, TKey>(gParam, fieldProp, fn);

		var bucketType = typeof(SqlGroupBucket<TKey>);
		var newExpr = Expression.MemberInit(
			Expression.New(bucketType),
			Expression.Bind(
				bucketType.GetProperty(nameof(SqlGroupBucket<TKey>.Key))!,
				Expression.Property(gParam, nameof(IGrouping<TKey, TFact>.Key))
			),
			Expression.Bind(bucketType.GetProperty(nameof(SqlGroupBucket<TKey>.Value))!, valueExpr)
		);

		var selectLambda = Expression.Lambda<Func<IGrouping<TKey, TFact>, SqlGroupBucket<TKey>>>(newExpr, gParam);
		IQueryable<SqlGroupBucket<TKey>> projected = grouped.Select(selectLambda);

		projected = string.Equals(sortDirection, "asc", StringComparison.OrdinalIgnoreCase)
			? projected.OrderBy(b => b.Value)
			: projected.OrderByDescending(b => b.Value);

		if (top is > 0)
			projected = projected.Take(top.Value);

		// Executes single SQL GROUP BY + ORDER BY + TOP query!
		var sqlRows = await projected.ToListSmartAsync(ct);

		return sqlRows
			.Select(r => new Dictionary<string, object?> { [groupProp.Name] = r.Key?.ToString() ?? "Unknown", ["value"] = r.Value })
			.ToList();
	}

	public static Expression BuildGroupingAggregateExpression<TFact, TKey>(ParameterExpression gParam, PropertyInfo? fieldProp, string fn)
	{
		if (fn == "count" || fieldProp == null)
		{
			var countMethod = typeof(Enumerable)
				.GetMethods(BindingFlags.Public | BindingFlags.Static)
				.First(m => m.Name == nameof(Enumerable.Count) && m.GetParameters().Length == 1)
				.MakeGenericMethod(typeof(TFact));

			return Expression.Convert(Expression.Call(null, countMethod, gParam), typeof(decimal));
		}

		var itemParam = Expression.Parameter(typeof(TFact), "item");
		var member = Expression.Property(itemParam, fieldProp);

		if (fn == "distinctcount")
		{
			var selectMethod = typeof(Enumerable)
				.GetMethods(BindingFlags.Public | BindingFlags.Static)
				.First(m => m.Name == nameof(Enumerable.Select) && m.GetParameters().Length == 2)
				.MakeGenericMethod(typeof(TFact), fieldProp.PropertyType);

			var distinctMethod = typeof(Enumerable)
				.GetMethods(BindingFlags.Public | BindingFlags.Static)
				.First(m => m.Name == nameof(Enumerable.Distinct) && m.GetParameters().Length == 1)
				.MakeGenericMethod(fieldProp.PropertyType);

			var countMethod = typeof(Enumerable)
				.GetMethods(BindingFlags.Public | BindingFlags.Static)
				.First(m => m.Name == nameof(Enumerable.Count) && m.GetParameters().Length == 1)
				.MakeGenericMethod(fieldProp.PropertyType);

			var selector = Expression.Lambda(member, itemParam);
			var selected = Expression.Call(null, selectMethod, gParam, selector);
			var distinct = Expression.Call(null, distinctMethod, selected);
			return Expression.Convert(Expression.Call(null, countMethod, distinct), typeof(decimal));
		}

		var decimalLambda = Expression.Lambda<Func<TFact, decimal>>(Expression.Convert(member, typeof(decimal)), itemParam);

		string aggMethodName = fn switch
		{
			"average" => nameof(Enumerable.Average),
			"min" => nameof(Enumerable.Min),
			"max" => nameof(Enumerable.Max),
			_ => nameof(Enumerable.Sum),
		};

		var aggMethod = typeof(Enumerable)
			.GetMethods(BindingFlags.Public | BindingFlags.Static)
			.First(m =>
				m.Name == aggMethodName
				&& m.IsGenericMethodDefinition
				&& m.GetGenericArguments().Length == 1
				&& m.GetParameters().Length == 2
				&& m.ReturnType == typeof(decimal)
			)
			.MakeGenericMethod(typeof(TFact));

		return Expression.Call(null, aggMethod, gParam, decimalLambda);
	}

	public static async Task<List<TFact>> MaterializeForInMemoryFallbackAsync<TFact>(IQueryable<TFact> filteredQuery, CancellationToken ct)
	{
		return await filteredQuery.ToListSmartAsync(ct);
	}

	private static object? ReadRangeBound(JsonElement obj, params string[] keys)
	{
		foreach (var k in keys)
		{
			foreach (var prop in obj.EnumerateObject())
			{
				if (!string.Equals(prop.Name, k, StringComparison.OrdinalIgnoreCase))
					continue;

				if (prop.Value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
					return null;

				if (prop.Value.ValueKind == JsonValueKind.String)
				{
					var s = prop.Value.GetString();
					return string.IsNullOrWhiteSpace(s) ? null : s.Trim();
				}

				if (prop.Value.ValueKind == JsonValueKind.Number)
					return prop.Value.GetDecimal();
			}
		}
		return null;
	}

	private static object? ReadDictRangeBound(IDictionary<string, object?> dict, params string[] keys)
	{
		foreach (var k in keys)
		{
			var match = dict.FirstOrDefault(kv => string.Equals(kv.Key, k, StringComparison.OrdinalIgnoreCase));
			if (!string.IsNullOrEmpty(match.Key) && match.Value != null)
			{
				var s = match.Value.ToString();
				if (!string.IsNullOrWhiteSpace(s))
					return s.Trim();
			}
		}
		return null;
	}

	private static IQueryable<TFact> ApplyRangeComparison<TFact>(
		IQueryable<TFact> query,
		PropertyInfo prop,
		object rawBound,
		bool isLowerBound
	)
		where TFact : class
	{
		Type targetType = Nullable.GetUnderlyingType(prop.PropertyType) ?? prop.PropertyType;
		object? convertedBound = null;
		bool useExclusiveLessThan = false;

		if (targetType == typeof(DateTime))
		{
			if (
				!DateTime.TryParse(
					rawBound.ToString(),
					CultureInfo.InvariantCulture,
					DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
					out var dt
				)
			)
				return query;

			// Inclusive date-only upper bound ("2026-09-30") -> "< 2026-10-01 00:00:00"
			if (!isLowerBound && rawBound.ToString()!.Length <= 10)
			{
				convertedBound = dt.Date.AddDays(1);
				useExclusiveLessThan = true;
			}
			else
			{
				convertedBound = dt;
			}
		}
		else if (targetType == typeof(DateOnly))
		{
			if (!DateOnly.TryParse(rawBound.ToString(), CultureInfo.InvariantCulture, out var dOnly))
				return query;
			convertedBound = dOnly;
		}
		else if (targetType == typeof(DateTimeOffset))
		{
			if (!DateTimeOffset.TryParse(rawBound.ToString(), CultureInfo.InvariantCulture, out var dto))
				return query;
			convertedBound =
				(!isLowerBound && rawBound.ToString()!.Length <= 10) ? new DateTimeOffset(dto.Date.AddDays(1), dto.Offset) : dto;
			useExclusiveLessThan = !isLowerBound && rawBound.ToString()!.Length <= 10;
		}
		else if (targetType == typeof(decimal) || targetType == typeof(int) || targetType == typeof(long) || targetType == typeof(double))
		{
			if (!decimal.TryParse(rawBound.ToString(), NumberStyles.Any, CultureInfo.InvariantCulture, out var dec))
				return query;
			convertedBound = Convert.ChangeType(dec, targetType, CultureInfo.InvariantCulture);
		}
		else
		{
			return query;
		}

		var param = Expression.Parameter(typeof(TFact), "x");
		Expression member = Expression.Property(param, prop);

		if (Nullable.GetUnderlyingType(prop.PropertyType) != null)
		{
			var hasValue = Expression.Property(member, "HasValue");
			var valExpr = Expression.Property(member, "Value");
			var constExpr = ParameterizedValue(convertedBound, targetType);
			var cmp = isLowerBound
				? Expression.GreaterThanOrEqual(valExpr, constExpr)
				: (useExclusiveLessThan ? Expression.LessThan(valExpr, constExpr) : Expression.LessThanOrEqual(valExpr, constExpr));

			return query.Where(Expression.Lambda<Func<TFact, bool>>(Expression.AndAlso(hasValue, cmp), param));
		}

		var nonNullConst = ParameterizedValue(convertedBound, targetType);
		var nonNullCmp = isLowerBound
			? Expression.GreaterThanOrEqual(member, nonNullConst)
			: (useExclusiveLessThan ? Expression.LessThan(member, nonNullConst) : Expression.LessThanOrEqual(member, nonNullConst));

		return query.Where(Expression.Lambda<Func<TFact, bool>>(nonNullCmp, param));
	}

	/// <summary>
	/// Emits a value as a closure-style member access (box.Value) instead of a literal Expression.Constant. EF Core
	/// parameterizes it, so the compiled-query cache key no longer changes with every distinct filter/search value
	/// (a literal makes each new value a fresh ~1s+ translation and bloats the query cache).
	/// </summary>
	private static Expression ParameterizedValue(object? value, Type type)
	{
		var boxType = typeof(ValueBox<>).MakeGenericType(type);
		var box = Activator.CreateInstance(boxType, new object?[] { value })!;
		return Expression.Property(Expression.Constant(box), boxType.GetProperty(nameof(ValueBox<int>.Value))!);
	}

	internal sealed class ValueBox<T>
	{
		public ValueBox(T value) => Value = value;

		public T Value { get; }
	}

	private static object? ConvertScalarValue(string strVal, Type targetType)
	{
		if (targetType == typeof(string))
			return strVal;
		if (targetType == typeof(int) && int.TryParse(strVal, out var i))
			return i;
		if (targetType == typeof(long) && long.TryParse(strVal, out var l))
			return l;
		if (targetType == typeof(decimal) && decimal.TryParse(strVal, out var d))
			return d;
		if (targetType == typeof(bool) && bool.TryParse(strVal, out var b))
			return b;
		if (targetType == typeof(DateTime) && DateTime.TryParse(strVal, out var dt))
			return dt;
		return null;
	}

	private static object? UnwrapJsonElement(object? value)
	{
		if (value is not JsonElement je)
			return value;

		return je.ValueKind switch
		{
			JsonValueKind.String => je.GetString(),
			JsonValueKind.Number => je.TryGetInt64(out var l) ? l : je.GetDecimal(),
			JsonValueKind.True => true,
			JsonValueKind.False => false,
			JsonValueKind.Null or JsonValueKind.Undefined => null,
			JsonValueKind.Array => je.EnumerateArray().Select(x => UnwrapJsonElement(x)).ToList(),
			_ => je.ToString(),
		};
	}

	private static bool TryConvert(object? raw, Type targetType, out object? converted)
	{
		converted = null;
		if (raw == null)
			return false;

		try
		{
			if (targetType == typeof(string))
			{
				converted = raw.ToString();
				return true;
			}
			if (targetType == typeof(bool))
			{
				if (raw is bool b)
				{
					converted = b;
					return true;
				}
				if (bool.TryParse(raw.ToString(), out var parsedBool))
				{
					converted = parsedBool;
					return true;
				}
				return false;
			}
			if (targetType == typeof(Guid))
			{
				if (Guid.TryParse(raw.ToString(), out var g))
				{
					converted = g;
					return true;
				}
				return false;
			}

			converted = Convert.ChangeType(raw, targetType);
			return true;
		}
		catch
		{
			return false;
		}
	}

	private static string EscapeLikePattern(string input)
	{
		return input.Replace("[", "[[]").Replace("%", "[%]").Replace("_", "[_]");
	}

	private sealed class SqlGroupBucket<TKey>
	{
		public TKey Key { get; set; } = default!;
		public decimal Value { get; set; }
	}
}
