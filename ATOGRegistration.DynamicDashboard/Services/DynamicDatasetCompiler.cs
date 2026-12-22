using System.Collections.Concurrent;
using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ATOGRegistration.DynamicDashboard.Contracts;
using ATOGRegistration.DynamicDashboard.Contracts.DTOs.DynamicReport;
using ATOGRegistration.DynamicDashboard.Data;
using ATOGRegistration.DynamicDashboard.Reporting;
using ATOGRegistration.DynamicDashboard.Services.Interfaces;

namespace ATOGRegistration.DynamicDashboard.Services
{
	public sealed class DynamicDatasetCompiler : IDynamicDatasetCompiler
	{
		private readonly IDomainCatalogRegistry _catalog;

		private readonly ConcurrentDictionary<string, LambdaExpression> _projectionCache = new(StringComparer.OrdinalIgnoreCase);
		private readonly ConcurrentDictionary<string, LambdaExpression> _filterCache = new(StringComparer.OrdinalIgnoreCase);

		private static readonly MethodInfo QueryableWhereMethod = typeof(Queryable)
			.GetMethods(BindingFlags.Public | BindingFlags.Static)
			.Single(m =>
				m.Name == nameof(Queryable.Where)
				&& m.IsGenericMethodDefinition
				&& m.GetParameters().Length == 2
				&& m.GetParameters()[1].ParameterType.GetGenericArguments()[0].GetGenericArguments().Length == 2
			);

		private static readonly MethodInfo QueryableSelectMethod = typeof(Queryable)
			.GetMethods(BindingFlags.Public | BindingFlags.Static)
			.Single(m =>
				m.Name == nameof(Queryable.Select)
				&& m.IsGenericMethodDefinition
				&& m.GetParameters().Length == 2
				&& m.GetParameters()[1].ParameterType.GetGenericArguments()[0].GetGenericArguments().Length == 2
			);

		private static readonly MethodInfo QueryableOrderByMethod = typeof(Queryable)
			.GetMethods(BindingFlags.Public | BindingFlags.Static)
			.Single(m => m.Name == nameof(Queryable.OrderBy) && m.IsGenericMethodDefinition && m.GetParameters().Length == 2);

		private static readonly MethodInfo QueryableOrderByDescendingMethod = typeof(Queryable)
			.GetMethods(BindingFlags.Public | BindingFlags.Static)
			.Single(m => m.Name == nameof(Queryable.OrderByDescending) && m.IsGenericMethodDefinition && m.GetParameters().Length == 2);

		private static readonly MethodInfo QueryableGroupByMethod = typeof(Queryable)
			.GetMethods(BindingFlags.Public | BindingFlags.Static)
			.Single(m =>
				m.Name == nameof(Queryable.GroupBy)
				&& m.IsGenericMethodDefinition
				&& m.GetParameters().Length == 2
				&& m.GetParameters()[1].ParameterType.GetGenericArguments()[0].GetGenericArguments().Length == 2
			);

		private static readonly MethodInfo QueryableAnyMethod = typeof(Queryable)
			.GetMethods(BindingFlags.Public | BindingFlags.Static)
			.Single(m => m.Name == nameof(Queryable.Any) && m.IsGenericMethodDefinition && m.GetParameters().Length == 1);

		private static readonly MethodInfo QueryableFirstOrDefaultMethod = typeof(Queryable)
			.GetMethods(BindingFlags.Public | BindingFlags.Static)
			.Single(m => m.Name == nameof(Queryable.FirstOrDefault) && m.IsGenericMethodDefinition && m.GetParameters().Length == 1);

		private static readonly MethodInfo EnumerableWhereMethod = typeof(Enumerable)
			.GetMethods(BindingFlags.Public | BindingFlags.Static)
			.Single(m =>
				m.Name == nameof(Enumerable.Where)
				&& m.IsGenericMethodDefinition
				&& m.GetParameters().Length == 2
				&& m.GetParameters()[1].ParameterType.GetGenericArguments().Length == 2
			);

		private static readonly MethodInfo EnumerableSelectMethod = typeof(Enumerable)
			.GetMethods(BindingFlags.Public | BindingFlags.Static)
			.Single(m =>
				m.Name == nameof(Enumerable.Select)
				&& m.IsGenericMethodDefinition
				&& m.GetParameters().Length == 2
				&& m.GetParameters()[1].ParameterType.GetGenericArguments().Length == 2
			);

		private static readonly MethodInfo EnumerableFirstOrDefaultMethod = typeof(Enumerable)
			.GetMethods(BindingFlags.Public | BindingFlags.Static)
			.Single(m => m.Name == nameof(Enumerable.FirstOrDefault) && m.IsGenericMethodDefinition && m.GetParameters().Length == 1);

		private static readonly MethodInfo EnumerableCountMethod = typeof(Enumerable)
			.GetMethods(BindingFlags.Public | BindingFlags.Static)
			.Single(m => m.Name == nameof(Enumerable.Count) && m.IsGenericMethodDefinition && m.GetParameters().Length == 1);

		private static readonly MethodInfo StringContainsMethod = typeof(string).GetMethod(
			nameof(string.Contains),
			new[] { typeof(string) }
		)!;

		private static readonly MethodInfo ObjectToStringMethod = typeof(object).GetMethod(nameof(object.ToString), Type.EmptyTypes)!;

		private static readonly MethodInfo JsonValueMethod =
			typeof(SqlJsonFunctions).GetMethod(nameof(SqlJsonFunctions.JsonValue), new[] { typeof(string), typeof(string) })
			?? throw new InvalidOperationException("SqlJsonFunctions.JsonValue was not found.");

		private static readonly MethodInfo ConvertToDecimalMethod = typeof(Convert).GetMethod(
			nameof(Convert.ToDecimal),
			new[] { typeof(string) }
		)!;

		private static readonly MethodInfo JsonDateTimeMethod = typeof(SqlJsonFunctions).GetMethod(
			nameof(SqlJsonFunctions.JsonDateTime),
			new[] { typeof(string) }
		)!;

		private static readonly MethodInfo ConvertToInt32Method = typeof(Convert).GetMethod(
			nameof(Convert.ToInt32),
			new[] { typeof(string) }
		)!;

		private static readonly MethodInfo ConvertToInt64Method = typeof(Convert).GetMethod(
			nameof(Convert.ToInt64),
			new[] { typeof(string) }
		)!;

		private static readonly MethodInfo ConvertToInt16Method = typeof(Convert).GetMethod(
			nameof(Convert.ToInt16),
			new[] { typeof(string) }
		)!;

		private static readonly MethodInfo DbContextSetMethod = typeof(DbContext)
			.GetMethods(BindingFlags.Public | BindingFlags.Instance)
			.Single(m => m.Name == nameof(DbContext.Set) && m.IsGenericMethodDefinition && m.GetParameters().Length == 0);

		private static readonly MethodInfo GuidParseMethod = typeof(Guid).GetMethod(nameof(Guid.Parse), new[] { typeof(string) })!;

		public DynamicDatasetCompiler(IDomainCatalogRegistry catalog)
		{
			_catalog = catalog;
		}

		public void InvalidateCache(string datasetKey)
		{
			if (string.IsNullOrWhiteSpace(datasetKey))
				return;
			string prefix = $"{datasetKey.Trim()}:";

			foreach (var key in _projectionCache.Keys.Where(k => k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
				_projectionCache.TryRemove(key, out _);

			foreach (var key in _filterCache.Keys.Where(k => k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
				_filterCache.TryRemove(key, out _);
		}

		public IQueryable<DynamicFactRow> BuildQuery(IServiceProvider serviceProvider, DatasetDefinitionViewModel dataset)
			=> BuildScopedQueryAsync(serviceProvider, dataset).GetAwaiter().GetResult();

		public async Task<IQueryable<DynamicFactRow>> BuildScopedQueryAsync(
			IServiceProvider serviceProvider,
			DatasetDefinitionViewModel dataset,
			IReadOnlyCollection<string>? requiredSlots = null,
			CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(dataset);
			var entityType = _catalog.GetRootEntityType(serviceProvider, dataset.DomainRootKey);
			var root = CreateRootQuery(serviceProvider, dataset, requiredSlots);
			var scopePolicy = serviceProvider.GetRequiredService<IDynamicDashboardScopePolicy>();
			root = await scopePolicy.ApplyAsync(root, dataset.DomainRootKey, cancellationToken);
			return BuildQueryCore(serviceProvider, dataset, requiredSlots, entityType, root);
		}

		public IQueryable<DynamicFactRow> BuildQuery(
			IServiceProvider serviceProvider,
			DatasetDefinitionViewModel dataset,
			IReadOnlyCollection<string>? requiredSlots
		)
		{
			ArgumentNullException.ThrowIfNull(dataset);

			var entityType = _catalog.GetRootEntityType(serviceProvider, dataset.DomainRootKey);
			var root = CreateRootQuery(serviceProvider, dataset, requiredSlots);
			var scopePolicy = serviceProvider.GetRequiredService<IDynamicDashboardScopePolicy>();
			root = scopePolicy.ApplyAsync(root, dataset.DomainRootKey).GetAwaiter().GetResult();
			return BuildQueryCore(serviceProvider, dataset, requiredSlots, entityType, root);
		}

		private IQueryable<DynamicFactRow> BuildQueryCore(
			IServiceProvider serviceProvider,
			DatasetDefinitionViewModel dataset,
			IReadOnlyCollection<string>? requiredSlots,
			Type entityType,
			IQueryable rootQuery)
		{
			var fields = SelectFields(dataset.Fields, requiredSlots, out string slotSignature);
			var activeJoins = PruneUnusedJoins(dataset.Joins, fields);

			bool hasJoins = activeJoins.Count > 0;
			bool hasLookups = fields.Any(IsLookupField);

			var originalRoot = rootQuery;

			long versionTicks = dataset.UpdatedOn?.Ticks ?? 0;
			string versionKey = $"{dataset.DatasetKey}:{versionTicks}";

			if (dataset.BaseFilters is { Count: > 0 })
			{
				var filterLambda = _filterCache.GetOrAdd(versionKey, _ => CompileBaseFilterLambda(entityType, dataset.BaseFilters));

				var whereGeneric = QueryableWhereMethod.MakeGenericMethod(entityType);
				rootQuery = (IQueryable)whereGeneric.Invoke(null, new object[] { rootQuery, filterLambda })!;
			}

			LambdaExpression projectionLambda;

			if (hasJoins || hasLookups)
			{
				var context = ResolveSharedContext(serviceProvider, originalRoot, rootQuery, entityType);

				if (hasLookups)
					ValidateLookupEntitiesInModel(serviceProvider, _catalog, context, fields);

				Expression contextExpr = Expression.Property(
					Expression.Constant(new DbContextHolder(context)),
					nameof(DbContextHolder.Context)
				);

				rootQuery = ApplyInnerJoinPredicates(serviceProvider, _catalog, contextExpr, entityType, rootQuery, activeJoins);

				projectionLambda = CompileProjectionLambda(
					serviceProvider,
					_catalog,
					contextExpr,
					entityType,
					activeJoins,
					dataset.Fields,
					fields
				);
			}
			else
			{
				projectionLambda = _projectionCache.GetOrAdd(
					$"{versionKey}:{slotSignature}",
					_ => CompileProjectionLambda(serviceProvider, _catalog, null, entityType, activeJoins, dataset.Fields, fields)
				);
			}

			var selectGeneric = QueryableSelectMethod.MakeGenericMethod(entityType, typeof(DynamicFactRow));
			var projectedQuery = (IQueryable<DynamicFactRow>)selectGeneric.Invoke(null, new object[] { rootQuery, projectionLambda })!;

			// Force a derived-table boundary in SQL when scalar subqueries (Lookups, LeftLatest, LeftAggregate) exist,
			// preventing SQL Server error: "Cannot perform an aggregate function on an expression containing an aggregate or a subquery."
			if (hasJoins || hasLookups)
			{
				projectedQuery = projectedQuery.Take(int.MaxValue);
			}

			return projectedQuery;
		}

		private IQueryable CreateRootQuery(IServiceProvider serviceProvider, DatasetDefinitionViewModel dataset, IReadOnlyCollection<string>? requiredSlots)
		{
			var fields = SelectFields(dataset.Fields, requiredSlots, out _);
			var joins = PruneUnusedJoins(dataset.Joins, fields);
			var hasLookups = fields.Any(IsLookupField);
			var needsUnified = joins.Count > 0 || (hasLookups && HasCrossModuleLookup(serviceProvider, _catalog, dataset.DomainRootKey, fields));
			return needsUnified
				? _catalog.CreateUnifiedQuery(serviceProvider, dataset.DomainRootKey)
				: _catalog.CreateRootQuery(serviceProvider, dataset.DomainRootKey);
		}

		// =========================================================================
		// Join Pruning & Context Routing Helpers
		// =========================================================================
		private static List<DatasetJoinDefinition> PruneUnusedJoins(
			List<DatasetJoinDefinition>? allJoins,
			List<DatasetFieldMapping> activeFields
		)
		{
			if (allJoins == null || allJoins.Count == 0)
				return new List<DatasetJoinDefinition>();

			var activeAliases = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

			foreach (var f in activeFields)
			{
				if (f.ExpressionKind != DatasetExpressionKind.None)
					continue;

				int dotIdx = f.SourcePath.IndexOf('.');
				if (dotIdx > 0)
					activeAliases.Add(f.SourcePath[..dotIdx].Trim());
			}

			foreach (var j in allJoins)
			{
				if (j.JoinType == DatasetJoinType.Inner && !string.IsNullOrWhiteSpace(j.Alias))
					activeAliases.Add(j.Alias.Trim());
			}

			for (int i = allJoins.Count - 1; i >= 0; i--)
			{
				var j = allJoins[i];
				if (!activeAliases.Contains(j.Alias))
					continue;

				int dotIdx = j.LocalKeyPath.IndexOf('.');
				if (dotIdx > 0)
					activeAliases.Add(j.LocalKeyPath[..dotIdx].Trim());
			}

			return allJoins.Where(j => activeAliases.Contains(j.Alias)).ToList();
		}

		private static bool HasCrossModuleLookup(
			IServiceProvider serviceProvider,
			IDomainCatalogRegistry catalog,
			string rootKey,
			IEnumerable<DatasetFieldMapping> fields
		)
		{
			string rootPrefix = rootKey.Contains('.') ? rootKey[..rootKey.IndexOf('.')] : rootKey;
			foreach (var f in fields.Where(IsLookupField))
			{
				string lookupKey = f.LookupEntityKey!;
				string lookupPrefix = lookupKey.Contains('.') ? lookupKey[..lookupKey.IndexOf('.')] : lookupKey;
				if (!string.Equals(rootPrefix, lookupPrefix, StringComparison.OrdinalIgnoreCase))
					return true;
			}
			return false;
		}

		private static IQueryable ApplyInnerJoinPredicates(
			IServiceProvider serviceProvider,
			IDomainCatalogRegistry catalog,
			Expression contextExpr,
			Type rootEntityType,
			IQueryable rootQuery,
			List<DatasetJoinDefinition> activeJoins
		)
		{
			if (!activeJoins.Any(j => j.JoinType == DatasetJoinType.Inner))
				return rootQuery;

			var param = Expression.Parameter(rootEntityType, "x");
			var aliasMap = BuildJoinExpressionMap(
				serviceProvider,
				catalog,
				contextExpr,
				param,
				activeJoins,
				Array.Empty<DatasetFieldMapping>()
			);

			foreach (var join in activeJoins.Where(j => j.JoinType == DatasetJoinType.Inner))
			{
				Type targetType = catalog.GetRootEntityType(serviceProvider, join.TargetEntityKey);
				var filteredTargetQuery = BuildFilteredTargetSubquery(contextExpr, targetType, param, aliasMap, join);

				var anyCall = Expression.Call(QueryableAnyMethod.MakeGenericMethod(targetType), filteredTargetQuery);

				var whereLambda = Expression.Lambda(anyCall, param);
				var whereGeneric = QueryableWhereMethod.MakeGenericMethod(rootEntityType);
				rootQuery = (IQueryable)whereGeneric.Invoke(null, new object[] { rootQuery, whereLambda })!;
			}

			return rootQuery;
		}

		// =========================================================================
		// Projection & Join Subquery Compilation
		// =========================================================================
		private static LambdaExpression CompileProjectionLambda(
			IServiceProvider serviceProvider,
			IDomainCatalogRegistry catalog,
			Expression? contextExpr,
			Type entityType,
			List<DatasetJoinDefinition> activeJoins,
			List<DatasetFieldMapping> allDatasetFields,
			List<DatasetFieldMapping> projectedFields
		)
		{
			var param = Expression.Parameter(entityType, "x");
			var bindings = new List<MemberBinding>(projectedFields.Count);

			var aliasMap =
				(activeJoins.Count > 0 && contextExpr != null)
					? BuildJoinExpressionMap(serviceProvider, catalog, contextExpr, param, activeJoins, projectedFields)
					: new Dictionary<string, JoinBindingContext>(StringComparer.OrdinalIgnoreCase);

			var fieldsByKey = allDatasetFields.ToDictionary(f => f.Key, StringComparer.OrdinalIgnoreCase);
			var compiledCache = new Dictionary<string, Expression>(StringComparer.OrdinalIgnoreCase);
			var visiting = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

			Expression ResolveFieldValueExpression(DatasetFieldMapping targetField)
			{
				if (compiledCache.TryGetValue(targetField.Key, out var cached))
					return cached;

				if (!visiting.Add(targetField.Key))
					throw new InvalidOperationException($"Circular formula reference detected involving '{targetField.Key}'.");

				Expression expr;
				if (targetField.ExpressionKind == DatasetExpressionKind.RowFormula)
				{
					expr = DatasetFormulaEngine.CompileSqlExpression(
						targetField.Formula ?? throw new InvalidOperationException($"Formula missing on '{targetField.Key}'."),
						refKey =>
						{
							if (!fieldsByKey.TryGetValue(refKey, out var depField))
								throw new InvalidOperationException(
									$"Calculated field '{targetField.Key}' references unknown field '[{refKey}]'."
								);
							return ResolveFieldValueExpression(depField);
						},
						CoerceToSlotType
					);
				}
				else
				{
					expr = ResolveFieldSourceExpression(param, aliasMap, targetField);

					if (!string.IsNullOrWhiteSpace(targetField.JsonPath))
					{
						var slotProp = typeof(DynamicFactRow).GetProperty(
							targetField.SlotName,
							BindingFlags.Public | BindingFlags.Instance
						);
						string effectiveJsonType =
							slotProp?.PropertyType == typeof(string)
							&& !string.Equals(targetField.DataType, "boolean", StringComparison.OrdinalIgnoreCase)
							&& !string.Equals(targetField.DataType, "bool", StringComparison.OrdinalIgnoreCase)
								? "string"
								: targetField.DataType;

						expr = BuildJsonValueExpression(expr, targetField.JsonPath, effectiveJsonType);
					}

					if (IsLookupField(targetField))
					{
						expr = BuildLookupSubqueryExpression(
							serviceProvider,
							catalog,
							contextExpr ?? throw new InvalidOperationException("A DbContext expression is required for lookup fields."),
							expr,
							targetField.LookupEntityKey!,
							targetField.LookupKeyProperty!,
							targetField.LookupDisplayProperty!
						);
					}
				}

				visiting.Remove(targetField.Key);
				compiledCache[targetField.Key] = expr;
				return expr;
			}

			foreach (var field in projectedFields)
			{
				if (string.IsNullOrWhiteSpace(field.SlotName))
					continue;

				var slotProp =
					typeof(DynamicFactRow).GetProperty(field.SlotName, BindingFlags.Public | BindingFlags.Instance)
					?? throw new InvalidOperationException($"Invalid DynamicFactRow slot '{field.SlotName}'.");

				Expression rawExpr = ResolveFieldValueExpression(field);
				Expression coercedExpr = CoerceToSlotType(rawExpr, slotProp.PropertyType);
				bindings.Add(Expression.Bind(slotProp, coercedExpr));
			}

			var memberInit = Expression.MemberInit(Expression.New(typeof(DynamicFactRow)), bindings);
			return Expression.Lambda(memberInit, param);
		}

		private sealed class JoinBindingContext
		{
			public required DatasetJoinDefinition Definition { get; init; }
			public required Expression SubqueryExpr { get; init; } // FirstOrDefault() entity or SqlAggBucket
			public Dictionary<string, PropertyInfo> AggregateSlotMap { get; } = new(StringComparer.OrdinalIgnoreCase);
		}

		private static Dictionary<string, JoinBindingContext> BuildJoinExpressionMap(
			IServiceProvider serviceProvider,
			IDomainCatalogRegistry catalog,
			Expression contextExpr,
			ParameterExpression rootParam,
			List<DatasetJoinDefinition> activeJoins,
			IReadOnlyCollection<DatasetFieldMapping> activeFields
		)
		{
			var map = new Dictionary<string, JoinBindingContext>(StringComparer.OrdinalIgnoreCase);

			foreach (var join in activeJoins)
			{
				Type targetType = catalog.GetRootEntityType(serviceProvider, join.TargetEntityKey);
				Expression filteredTarget = BuildFilteredTargetSubquery(contextExpr, targetType, rootParam, map, join);

				if (join.JoinType == DatasetJoinType.LeftAggregate)
				{
					var aggFields = activeFields
						.Where(f => f.SourcePath.StartsWith($"{join.Alias}.", StringComparison.OrdinalIgnoreCase))
						.ToList();

					var (aggSubqueryExpr, slotMap) = BuildAggregateJoinSubquery(targetType, filteredTarget, join.Alias, aggFields);
					var ctx = new JoinBindingContext { Definition = join, SubqueryExpr = aggSubqueryExpr };
					foreach (var kv in slotMap)
						ctx.AggregateSlotMap[kv.Key] = kv.Value;

					map[join.Alias] = ctx;
				}
				else
				{
					Expression orderedOrFiltered = filteredTarget;

					if (join.JoinType == DatasetJoinType.LeftLatest && !string.IsNullOrWhiteSpace(join.OrderByPath))
					{
						var tParam = Expression.Parameter(targetType, "o");
						Expression orderPropExpr = BuildPathExpression(tParam, tParam, join.OrderByPath.Trim());
						var orderLambda = Expression.Lambda(orderPropExpr, tParam);

						var orderMethod = (
							join.OrderDirection == DatasetSortDirection.Asc ? QueryableOrderByMethod : QueryableOrderByDescendingMethod
						).MakeGenericMethod(targetType, orderPropExpr.Type);

						orderedOrFiltered = Expression.Call(orderMethod, orderedOrFiltered, orderLambda);
					}

					var firstOrDefaultExpr = Expression.Call(
						QueryableFirstOrDefaultMethod.MakeGenericMethod(targetType),
						orderedOrFiltered
					);

					map[join.Alias] = new JoinBindingContext { Definition = join, SubqueryExpr = firstOrDefaultExpr };
				}
			}

			return map;
		}

		private static Expression BuildFilteredTargetSubquery(
			Expression contextExpr,
			Type targetType,
			ParameterExpression rootParam,
			Dictionary<string, JoinBindingContext> priorJoins,
			DatasetJoinDefinition join
		)
		{
			Expression targetSetExpr = Expression.Call(contextExpr, DbContextSetMethod.MakeGenericMethod(targetType));

			// Resolve local key on root entity or an earlier join alias
			Expression localKeyExpr = ResolveAliasedOrRootPath(rootParam, priorJoins, join.LocalKeyPath.Trim());

			var tParam = Expression.Parameter(targetType, "j");
			Expression foreignKeyExpr = BuildPathExpression(tParam, tParam, join.ForeignKeyPath.Trim());

			Expression predicate = BuildKeyMatchExpression(foreignKeyExpr, localKeyExpr);

			if (join.Filters is { Count: > 0 })
			{
				Expression? filtersPredicate = null;
				foreach (var filter in join.Filters)
				{
					if (string.IsNullOrWhiteSpace(filter.SourcePath))
						continue;

					var memberExpr = BuildPathExpression(tParam, tParam, filter.SourcePath.Trim());
					var filterPred = BuildComparisonExpression(memberExpr, filter.Operator, filter.Value);
					filtersPredicate = filtersPredicate == null
						? filterPred
						: join.FilterLogic == DatasetFilterLogic.Or
							? Expression.OrElse(filtersPredicate, filterPred)
							: Expression.AndAlso(filtersPredicate, filterPred);
				}

				if (filtersPredicate != null)
					predicate = Expression.AndAlso(predicate, filtersPredicate);
			}

			var whereLambda = Expression.Lambda(predicate, tParam);
			return Expression.Call(QueryableWhereMethod.MakeGenericMethod(targetType), targetSetExpr, whereLambda);
		}

		private static (Expression SubqueryExpr, Dictionary<string, PropertyInfo> SlotMap) BuildAggregateJoinSubquery(
			Type targetType,
			Expression filteredTargetQuery,
			string alias,
			List<DatasetFieldMapping> aggFields
		)
		{
			// GroupBy(t => 1) so EF translates into a single correlated OUTER APPLY aggregate subquery
			var tParam = Expression.Parameter(targetType, "a");
			var constOneLambda = Expression.Lambda(Expression.Constant(1), tParam);
			var groupedCall = Expression.Call(
				QueryableGroupByMethod.MakeGenericMethod(targetType, typeof(int)),
				filteredTargetQuery,
				constOneLambda
			);

			Type groupingType = typeof(IGrouping<,>).MakeGenericType(typeof(int), targetType);
			var gParam = Expression.Parameter(groupingType, "g");

			var bucketType = typeof(SqlJoinAggBucket);
			var bindings = new List<MemberBinding>(aggFields.Count);
			var slotMap = new Dictionary<string, PropertyInfo>(StringComparer.OrdinalIgnoreCase);

			int slotIdx = 0;
			foreach (var field in aggFields)
			{
				if (slotIdx >= 8)
					throw new InvalidOperationException($"LeftAggregate join '{alias}' supports up to 8 aggregated fields.");

				var bucketProp = bucketType.GetProperty($"M{slotIdx}")!;
				string subPath = field.SourcePath[(alias.Length + 1)..].Trim();
				var fn = field.AggregateFunction ?? DatasetAggregateFunction.Count;

				Expression aggExpr = BuildAggregateProjectionExpression(targetType, gParam, subPath, fn);
				bindings.Add(Expression.Bind(bucketProp, aggExpr));
				slotMap[field.Key] = bucketProp;
				slotIdx++;
			}

			var memberInit = Expression.MemberInit(Expression.New(bucketType), bindings);
			var selectLambda = Expression.Lambda(memberInit, gParam);

			var selectCall = Expression.Call(QueryableSelectMethod.MakeGenericMethod(groupingType, bucketType), groupedCall, selectLambda);

			var firstOrDefaultCall = Expression.Call(QueryableFirstOrDefaultMethod.MakeGenericMethod(bucketType), selectCall);

			return (firstOrDefaultCall, slotMap);
		}

		private static Expression BuildAggregateProjectionExpression(
			Type elementType,
			ParameterExpression gParam,
			string memberPath,
			DatasetAggregateFunction fn
		)
		{
			if (fn == DatasetAggregateFunction.Count || memberPath.Equals("$const:1", StringComparison.OrdinalIgnoreCase))
			{
				var countCall = Expression.Call(EnumerableCountMethod.MakeGenericMethod(elementType), gParam);
				return Expression.Convert(countCall, typeof(decimal));
			}

			var itemParam = Expression.Parameter(elementType, "item");
			Expression rawMember = BuildPathExpression(itemParam, itemParam, memberPath);

			if (fn == DatasetAggregateFunction.DistinctCount)
			{
				var selectMethod = EnumerableSelectMethod.MakeGenericMethod(elementType, rawMember.Type);
				var distinctMethod = typeof(Enumerable)
					.GetMethods(BindingFlags.Public | BindingFlags.Static)
					.Single(m => m.Name == nameof(Enumerable.Distinct) && m.IsGenericMethodDefinition && m.GetParameters().Length == 1)
					.MakeGenericMethod(rawMember.Type);
				var countMethod = EnumerableCountMethod.MakeGenericMethod(rawMember.Type);

				var selected = Expression.Call(selectMethod, gParam, Expression.Lambda(rawMember, itemParam));
				var distinct = Expression.Call(distinctMethod, selected);
				return Expression.Convert(Expression.Call(countMethod, distinct), typeof(decimal));
			}

			Expression decimalMember = CoerceToSlotType(rawMember, typeof(decimal));
			var decimalLambda = Expression.Lambda(decimalMember, itemParam);

			string methodName = fn switch
			{
				DatasetAggregateFunction.Average => nameof(Enumerable.Average),
				DatasetAggregateFunction.Min => nameof(Enumerable.Min),
				DatasetAggregateFunction.Max => nameof(Enumerable.Max),
				_ => nameof(Enumerable.Sum),
			};

			var aggMethod = typeof(Enumerable)
				.GetMethods(BindingFlags.Public | BindingFlags.Static)
				.First(m =>
					m.Name == methodName
					&& m.IsGenericMethodDefinition
					&& m.GetGenericArguments().Length == 1
					&& m.GetParameters().Length == 2
					&& m.ReturnType == typeof(decimal)
				)
				.MakeGenericMethod(elementType);

			return Expression.Call(aggMethod, gParam, decimalLambda);
		}

		private static Expression ResolveFieldSourceExpression(
			ParameterExpression rootParam,
			Dictionary<string, JoinBindingContext> aliasMap,
			DatasetFieldMapping field
		)
		{
			string path = field.SourcePath.Trim();
			int dotIdx = path.IndexOf('.');

			if (dotIdx > 0)
			{
				string prefix = path[..dotIdx];
				if (aliasMap.TryGetValue(prefix, out var joinCtx))
				{
					if (joinCtx.Definition.JoinType == DatasetJoinType.LeftAggregate)
					{
						if (!joinCtx.AggregateSlotMap.TryGetValue(field.Key, out var bucketProp))
							throw new InvalidOperationException(
								$"Field '{field.Key}' was not registered in LeftAggregate join '{prefix}'."
							);

						var nullCheck = Expression.NotEqual(joinCtx.SubqueryExpr, Expression.Constant(null, typeof(SqlJoinAggBucket)));
						var propAccess = Expression.Property(joinCtx.SubqueryExpr, bucketProp);
						return Expression.Condition(nullCheck, propAccess, Expression.Constant(0m));
					}

					string remainingPath = path[(dotIdx + 1)..];
					Expression memberExpr = BuildPathExpression(rootParam, joinCtx.SubqueryExpr, remainingPath);

					// For LEFT / LeftLatest joins, the joined entity (SubqueryExpr) can be NULL at runtime.
					// Lift non-nullable value types (decimal, int, bool, DateTime, enums) to Nullable<T> so EF's
					// shaper doesn't throw "Nullable object must have a value" when the OUTER APPLY yields NULL.
					if (
						joinCtx.Definition.JoinType != DatasetJoinType.Inner
						&& memberExpr.Type.IsValueType
						&& Nullable.GetUnderlyingType(memberExpr.Type) == null
					)
					{
						Type nullableType = typeof(Nullable<>).MakeGenericType(memberExpr.Type);
						var hasJoinedRow = Expression.NotEqual(joinCtx.SubqueryExpr, Expression.Constant(null, joinCtx.SubqueryExpr.Type));

						return Expression.Condition(
							hasJoinedRow,
							Expression.Convert(memberExpr, nullableType),
							Expression.Constant(null, nullableType)
						);
					}

					return memberExpr;
				}
			}

			return BuildPathExpression(rootParam, rootParam, path);
		}

		private static Expression ResolveAliasedOrRootPath(
			ParameterExpression rootParam,
			Dictionary<string, JoinBindingContext> priorJoins,
			string path
		)
		{
			int dotIdx = path.IndexOf('.');
			if (dotIdx > 0)
			{
				string prefix = path[..dotIdx];
				if (priorJoins.TryGetValue(prefix, out var joinCtx))
				{
					string remaining = path[(dotIdx + 1)..];
					return BuildPathExpression(rootParam, joinCtx.SubqueryExpr, remaining);
				}
			}

			return BuildPathExpression(rootParam, rootParam, path);
		}

		private static Expression BuildKeyMatchExpression(Expression foreignKeyExpr, Expression localKeyExpr)
		{
			if (foreignKeyExpr.Type == localKeyExpr.Type)
				return Expression.Equal(foreignKeyExpr, localKeyExpr);

			Type nonNullFk = Nullable.GetUnderlyingType(foreignKeyExpr.Type) ?? foreignKeyExpr.Type;
			Type nonNullLk = Nullable.GetUnderlyingType(localKeyExpr.Type) ?? localKeyExpr.Type;

			if (nonNullFk == nonNullLk)
			{
				Expression left = foreignKeyExpr.Type != nonNullFk ? Expression.Convert(foreignKeyExpr, nonNullFk) : foreignKeyExpr;
				Expression right = localKeyExpr.Type != nonNullLk ? Expression.Convert(localKeyExpr, nonNullLk) : localKeyExpr;
				return Expression.Equal(left, right);
			}

			// Bridge string <-> Guid / long / int / short / decimal (e.g. Application.Id nvarchar(450) == SubjectId)
			if (nonNullLk == typeof(string) && nonNullFk != typeof(string))
			{
				var notNullOrEmpty = Expression.AndAlso(
					Expression.NotEqual(localKeyExpr, Expression.Constant(null, typeof(string))),
					Expression.NotEqual(localKeyExpr, Expression.Constant(string.Empty, typeof(string)))
				);

				Expression convertedLocal = ConvertStringExpressionToTargetType(localKeyExpr, nonNullFk);
				if (foreignKeyExpr.Type != nonNullFk)
					convertedLocal = Expression.Convert(convertedLocal, foreignKeyExpr.Type);

				return Expression.AndAlso(notNullOrEmpty, Expression.Equal(foreignKeyExpr, convertedLocal));
			}

			if (nonNullFk == typeof(string) && nonNullLk != typeof(string))
			{
				Expression localAsString = CoerceToSlotType(localKeyExpr, typeof(string));
				return Expression.Equal(foreignKeyExpr, localAsString);
			}

			// Numeric widening (e.g. int == long)
			return Expression.Equal(Expression.Convert(foreignKeyExpr, typeof(decimal)), Expression.Convert(localKeyExpr, typeof(decimal)));
		}

		// =========================================================================
		// Standard Base Filters, JSON, Path, Lookup & Coercion Helpers
		// =========================================================================
		private static bool IsLookupField(DatasetFieldMapping f) =>
			!string.IsNullOrWhiteSpace(f.LookupEntityKey)
			&& !string.IsNullOrWhiteSpace(f.LookupKeyProperty)
			&& !string.IsNullOrWhiteSpace(f.LookupDisplayProperty);

		private static List<DatasetFieldMapping> SelectFields(
			IEnumerable<DatasetFieldMapping> allFields,
			IReadOnlyCollection<string>? requiredSlots,
			out string slotSignature
		)
		{
			var allList = allFields.Where(f => !string.IsNullOrWhiteSpace(f.SlotName)).ToList();

			if (requiredSlots == null)
			{
				slotSignature = "*";
				return allList;
			}

			var byKey = allList.ToDictionary(f => f.Key, StringComparer.OrdinalIgnoreCase);
			var wantedSlots = new HashSet<string>(requiredSlots, StringComparer.OrdinalIgnoreCase);

			bool added;
			do
			{
				added = false;
				foreach (
					var f in allList.Where(x => wantedSlots.Contains(x.SlotName) && x.ExpressionKind == DatasetExpressionKind.RowFormula)
				)
				{
					foreach (var refKey in DatasetFormulaEngine.ExtractReferencedKeys(f.Formula))
					{
						if (byKey.TryGetValue(refKey, out var dep) && wantedSlots.Add(dep.SlotName))
							added = true;
					}
				}
			} while (added);

			var selected = allList.Where(f => wantedSlots.Contains(f.SlotName)).ToList();
			slotSignature = string.Join(',', selected.Select(f => f.SlotName).OrderBy(n => n, StringComparer.OrdinalIgnoreCase));
			return selected;
		}

		private static void ValidateLookupEntitiesInModel(
			IServiceProvider serviceProvider,
			IDomainCatalogRegistry catalog,
			DbContext context,
			IEnumerable<DatasetFieldMapping> fields
		)
		{
			foreach (var f in fields.Where(IsLookupField))
			{
				var lookupType = catalog.GetRootEntityType(serviceProvider, f.LookupEntityKey!);
				if (context.Model.FindEntityType(lookupType) == null)
					throw new InvalidOperationException(
						$"Lookup entity '{lookupType.Name}' (field '{f.SlotName}') is not part of the active DbContext model."
					);
			}
		}

		private static LambdaExpression CompileBaseFilterLambda(Type entityType, List<DatasetBaseFilter> filters)
		{
			var param = Expression.Parameter(entityType, "x");
			Expression? combined = null;

			foreach (var filter in filters)
			{
				if (string.IsNullOrWhiteSpace(filter.SourcePath))
					continue;

				var memberExpr = BuildPathExpression(param, param, filter.SourcePath.Trim());
				var predicate = BuildComparisonExpression(memberExpr, filter.Operator, filter.Value);

				combined = combined == null ? predicate : Expression.AndAlso(combined, predicate);
			}

			combined ??= Expression.Constant(true);
			return Expression.Lambda(combined, param);
		}

		private static Expression BuildJsonValueExpression(Expression jsonColumnExpr, string jsonPath, string? dataType)
		{
			if (jsonColumnExpr.Type != typeof(string))
				throw new InvalidOperationException(
					$"JsonPath '{jsonPath}' can only be applied to a string column, not '{jsonColumnExpr.Type.Name}'."
				);

			string trimmed = jsonPath.Trim();
			string normalizedPath =
				trimmed.StartsWith("$.", StringComparison.Ordinal) || trimmed.StartsWith("$[", StringComparison.Ordinal)
					? trimmed
					: $"$.{trimmed.TrimStart('$', '.')}";

			Expression rawStringExpr = Expression.Call(
				JsonValueMethod,
				jsonColumnExpr,
				Expression.Constant(normalizedPath, typeof(string))
			);

			var isNullOrEmpty = Expression.OrElse(
				Expression.Equal(rawStringExpr, Expression.Constant(null, typeof(string))),
				Expression.Equal(rawStringExpr, Expression.Constant(string.Empty, typeof(string)))
			);

			switch ((dataType ?? "string").Trim().ToLowerInvariant())
			{
				case "number":
				case "decimal":
				case "int":
				case "integer":
					return Expression.Condition(
						isNullOrEmpty,
						Expression.Constant(null, typeof(decimal?)),
						Expression.Convert(Expression.Call(ConvertToDecimalMethod, rawStringExpr), typeof(decimal?))
					);

				case "date":
				case "datetime":
					return Expression.Condition(
						isNullOrEmpty,
						Expression.Constant(null, typeof(DateTime?)),
						Expression.Convert(Expression.Call(JsonDateTimeMethod, rawStringExpr), typeof(DateTime?))
					);

				case "bool":
				case "boolean":
					var lowered = Expression.Call(rawStringExpr, nameof(string.ToLower), Type.EmptyTypes);
					var isTrue = Expression.OrElse(
						Expression.Equal(lowered, Expression.Constant("true")),
						Expression.Equal(lowered, Expression.Constant("yes"))
					);

					return Expression.Condition(
						isNullOrEmpty,
						Expression.Constant(null, typeof(bool?)),
						Expression.Convert(isTrue, typeof(bool?))
					);

				default:
					return rawStringExpr;
			}
		}

		private static Expression BuildPathExpression(Expression rootParam, Expression currentExpr, string path)
		{
			if (path.Equals("$const:1", StringComparison.OrdinalIgnoreCase))
				return Expression.Constant(1m);

			var segments = path.Split('.', StringSplitOptions.RemoveEmptyEntries);
			Expression expr = currentExpr;

			for (int i = 0; i < segments.Length; i++)
			{
				string segment = segments[i];

				if (segment.EndsWith("[Effective]", StringComparison.OrdinalIgnoreCase))
				{
					string navName = segment[..^"[Effective]".Length];
					var navProp =
						expr.Type.GetProperty(navName, BindingFlags.Public | BindingFlags.Instance)
						?? throw new InvalidOperationException($"Navigation '{navName}' not found on '{expr.Type.Name}'.");

					Expression collectionExpr = Expression.Property(expr, navProp);
					Type elementType = GetCollectionElementType(navProp.PropertyType);

					string remainingPath = string.Join('.', segments.Skip(i + 1));
					if (string.IsNullOrEmpty(remainingPath))
						throw new InvalidOperationException($"SCD2 path '{path}' must specify a target property after '[Effective]'.");

					return BuildEffectiveSubqueryExpression(rootParam, collectionExpr, elementType, remainingPath);
				}

				var prop =
					expr.Type.GetProperty(segment, BindingFlags.Public | BindingFlags.Instance)
					?? throw new InvalidOperationException($"Property '{segment}' not found on '{expr.Type.Name}'.");

				expr = Expression.Property(expr, prop);
			}

			return expr;
		}

		private static Expression BuildEffectiveSubqueryExpression(
			Expression rootParam,
			Expression collectionExpr,
			Type historyElementType,
			string remainingPath
		)
		{
			var hParam = Expression.Parameter(historyElementType, "h");
			var effFromProp = historyElementType.GetProperty("EffectiveFrom", BindingFlags.Public | BindingFlags.Instance)!;
			var effToProp = historyElementType.GetProperty("EffectiveTo", BindingFlags.Public | BindingFlags.Instance)!;

			Expression anchorDateExpr = ResolveAnchorDateExpression(rootParam);

			Expression fromExpr = Expression.Property(hParam, effFromProp);
			Expression toExpr = Expression.Property(hParam, effToProp);

			if (fromExpr.Type == typeof(DateTime?))
				fromExpr = Expression.Coalesce(fromExpr, Expression.Constant(DateTime.MinValue));
			if (toExpr.Type == typeof(DateTime?))
				toExpr = Expression.Coalesce(toExpr, Expression.Constant(DateTime.MaxValue));

			var condFrom = Expression.LessThanOrEqual(fromExpr, anchorDateExpr);
			var condTo = Expression.GreaterThanOrEqual(toExpr, anchorDateExpr);
			var whereLambda = Expression.Lambda(Expression.AndAlso(condFrom, condTo), hParam);

			var whereCall = Expression.Call(EnumerableWhereMethod.MakeGenericMethod(historyElementType), collectionExpr, whereLambda);

			var selectBody = BuildPathExpression(rootParam, hParam, remainingPath);
			var selectLambda = Expression.Lambda(selectBody, hParam);

			var selectCall = Expression.Call(
				EnumerableSelectMethod.MakeGenericMethod(historyElementType, selectBody.Type),
				whereCall,
				selectLambda
			);

			return Expression.Call(EnumerableFirstOrDefaultMethod.MakeGenericMethod(selectBody.Type), selectCall);
		}

		private static Expression ResolveAnchorDateExpression(Expression rootParam)
		{
			string[] candidates = { "EffectiveFrom", "DateOfJoining", "StartDate", "VisitDate", "TransDate" };
			foreach (var name in candidates)
			{
				var prop = rootParam.Type.GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
				if (prop == null)
					continue;

				if (prop.PropertyType == typeof(DateTime))
					return Expression.Property(rootParam, prop);

				if (prop.PropertyType == typeof(DateTime?))
					return Expression.Coalesce(
						Expression.Property(rootParam, prop),
						Expression.Property(null, typeof(DateTime), nameof(DateTime.UtcNow))
					);
			}

			return Expression.Property(null, typeof(DateTime), nameof(DateTime.UtcNow));
		}

		private static Expression CoerceToSlotType(Expression sourceExpr, Type targetType)
		{
			if (sourceExpr.Type == targetType)
				return sourceExpr;

			Type nonNullSource = Nullable.GetUnderlyingType(sourceExpr.Type) ?? sourceExpr.Type;

			if (targetType == typeof(string))
			{
				if (nonNullSource == typeof(bool))
				{
					Expression boolVal =
						sourceExpr.Type == typeof(bool?)
							? Expression.Equal(sourceExpr, Expression.Constant((bool?)true, typeof(bool?)))
							: sourceExpr;

					return Expression.Condition(
						boolVal,
						Expression.Constant("Yes", typeof(string)),
						Expression.Constant("No", typeof(string))
					);
				}

				if (nonNullSource.IsEnum)
				{
					return BuildEnumToStringExpression(sourceExpr);
				}

				if (sourceExpr.Type.IsValueType && Nullable.GetUnderlyingType(sourceExpr.Type) == null)
				{
					return Expression.Call(sourceExpr, ObjectToStringMethod);
				}

				if (Nullable.GetUnderlyingType(sourceExpr.Type) != null)
				{
					var hasValue = Expression.Property(sourceExpr, "HasValue");
					var valueProp = Expression.Property(sourceExpr, "Value");
					return Expression.Condition(
						hasValue,
						Expression.Call(valueProp, ObjectToStringMethod),
						Expression.Constant(null, typeof(string))
					);
				}

				return Expression.Condition(
					Expression.Equal(sourceExpr, Expression.Constant(null, sourceExpr.Type)),
					Expression.Constant(null, typeof(string)),
					Expression.Call(sourceExpr, ObjectToStringMethod)
				);
			}

			if (targetType == typeof(decimal))
			{
				if (sourceExpr.Type == typeof(string))
				{
					var isNullOrEmpty = Expression.OrElse(
						Expression.Equal(sourceExpr, Expression.Constant(null, typeof(string))),
						Expression.Equal(sourceExpr, Expression.Constant(string.Empty, typeof(string)))
					);

					return Expression.Condition(
						isNullOrEmpty,
						Expression.Constant(0m, typeof(decimal)),
						Expression.Call(ConvertToDecimalMethod, sourceExpr)
					);
				}

				if (Nullable.GetUnderlyingType(sourceExpr.Type) != null)
				{
					var coalesced = Expression.Coalesce(
						sourceExpr,
						Expression.Constant(Activator.CreateInstance(nonNullSource), nonNullSource)
					);
					return coalesced.Type == typeof(decimal) ? coalesced : Expression.Convert(coalesced, typeof(decimal));
				}

				return Expression.Convert(sourceExpr, typeof(decimal));
			}

			if (targetType == typeof(DateTime?))
			{
				if (sourceExpr.Type == typeof(string))
				{
					var isNullOrEmpty = Expression.OrElse(
						Expression.Equal(sourceExpr, Expression.Constant(null, typeof(string))),
						Expression.Equal(sourceExpr, Expression.Constant(string.Empty, typeof(string)))
					);

					return Expression.Condition(
						isNullOrEmpty,
						Expression.Constant(null, typeof(DateTime?)),
						Expression.Convert(Expression.Call(JsonDateTimeMethod, sourceExpr), typeof(DateTime?))
					);
				}

				if (sourceExpr.Type == typeof(DateTime))
					return Expression.Convert(sourceExpr, typeof(DateTime?));

				if (nonNullSource == typeof(DateOnly))
				{
					var toDateTime = typeof(DateOnly).GetMethod(nameof(DateOnly.ToDateTime), new[] { typeof(TimeOnly) })!;
					var minTime = Expression.Property(null, typeof(TimeOnly), nameof(TimeOnly.MinValue));

					if (sourceExpr.Type == typeof(DateOnly))
					{
						var dt = Expression.Call(sourceExpr, toDateTime, minTime);
						return Expression.Convert(dt, typeof(DateTime?));
					}

					var hasVal = Expression.Property(sourceExpr, "HasValue");
					var dtNullable = Expression.Convert(
						Expression.Call(Expression.Property(sourceExpr, "Value"), toDateTime, minTime),
						typeof(DateTime?)
					);

					return Expression.Condition(hasVal, dtNullable, Expression.Constant(null, typeof(DateTime?)));
				}
			}

			return Expression.Convert(sourceExpr, targetType);
		}

		private static Expression BuildComparisonExpression(Expression memberExpr, DatasetFilterOperator op, string? rawValue)
		{
			Type targetType = memberExpr.Type;
			Type nonNullType = Nullable.GetUnderlyingType(targetType) ?? targetType;

			if (op == DatasetFilterOperator.IsNull)
				return Expression.Equal(memberExpr, Expression.Constant(null, targetType));

			if (op == DatasetFilterOperator.IsNotNull)
				return Expression.NotEqual(memberExpr, Expression.Constant(null, targetType));

			if (rawValue == null)
			{
				var nullConst = Expression.Constant(null, targetType);
				return op == DatasetFilterOperator.Neq
					? Expression.NotEqual(memberExpr, nullConst)
					: Expression.Equal(memberExpr, nullConst);
			}

			if (op == DatasetFilterOperator.Contains && nonNullType == typeof(string))
			{
				var notNull = Expression.NotEqual(memberExpr, Expression.Constant(null, typeof(string)));
				var containsCall = Expression.Call(memberExpr, StringContainsMethod, Expression.Constant(rawValue));
				return Expression.AndAlso(notNull, containsCall);
			}

			object? typedVal = ConvertLiteral(rawValue, nonNullType);
			var constant = Expression.Constant(typedVal, targetType);

			return op switch
			{
				DatasetFilterOperator.Neq => Expression.NotEqual(memberExpr, constant),
				DatasetFilterOperator.Gt => Expression.GreaterThan(memberExpr, constant),
				DatasetFilterOperator.Gte => Expression.GreaterThanOrEqual(memberExpr, constant),
				DatasetFilterOperator.Lt => Expression.LessThan(memberExpr, constant),
				DatasetFilterOperator.Lte => Expression.LessThanOrEqual(memberExpr, constant),
				_ => Expression.Equal(memberExpr, constant),
			};
		}

		private static Expression BuildEnumToStringExpression(Expression enumMemberExpr)
		{
			Type? nullableUnderlying = Nullable.GetUnderlyingType(enumMemberExpr.Type);
			Type enumType = nullableUnderlying ?? enumMemberExpr.Type;
			Type underlyingIntegralType = Enum.GetUnderlyingType(enumType);

			Expression numericExpr =
				nullableUnderlying != null
					? Expression.Convert(enumMemberExpr, typeof(Nullable<>).MakeGenericType(underlyingIntegralType))
					: Expression.Convert(enumMemberExpr, underlyingIntegralType);

			Expression resultExpr = Expression.Constant(string.Empty, typeof(string));

			var values = Enum.GetValues(enumType);
			var names = Enum.GetNames(enumType);

			for (int i = values.Length - 1; i >= 0; i--)
			{
				object rawIntegralVal = Convert.ChangeType(values.GetValue(i)!, underlyingIntegralType);
				Expression constantVal =
					nullableUnderlying != null
						? Expression.Constant(rawIntegralVal, typeof(Nullable<>).MakeGenericType(underlyingIntegralType))
						: Expression.Constant(rawIntegralVal, underlyingIntegralType);

				Expression condition = Expression.Equal(numericExpr, constantVal);
				Expression nameConst = Expression.Constant(names[i], typeof(string));

				resultExpr = Expression.Condition(condition, nameConst, resultExpr);
			}

			if (nullableUnderlying != null)
			{
				var hasValue = Expression.Property(enumMemberExpr, "HasValue");
				resultExpr = Expression.Condition(hasValue, resultExpr, Expression.Constant(null, typeof(string)));
			}

			return resultExpr;
		}

		private static Expression BuildLookupSubqueryExpression(
			IServiceProvider serviceProvider,
			IDomainCatalogRegistry catalog,
			Expression contextExpr,
			Expression rawKeyExpr,
			string lookupEntityKey,
			string lookupKeyProperty,
			string lookupDisplayProperty
		)
		{
			Type lookupEntityType = catalog.GetRootEntityType(serviceProvider, lookupEntityKey);
			Expression lookupRootExpr = Expression.Call(contextExpr, DbContextSetMethod.MakeGenericMethod(lookupEntityType));

			var lParam = Expression.Parameter(lookupEntityType, "l");
			Expression lKeyExpr = BuildPathExpression(lParam, lParam, lookupKeyProperty);
			Type nonNullKeyType = Nullable.GetUnderlyingType(lKeyExpr.Type) ?? lKeyExpr.Type;

			Expression keyAsStringExpr = rawKeyExpr.Type == typeof(string) ? rawKeyExpr : CoerceToSlotType(rawKeyExpr, typeof(string));

			Expression predicateBody;

			if (nonNullKeyType == typeof(string))
			{
				predicateBody = Expression.Equal(lKeyExpr, keyAsStringExpr);
			}
			else
			{
				var hasValueCond = Expression.AndAlso(
					Expression.NotEqual(keyAsStringExpr, Expression.Constant(null, typeof(string))),
					Expression.NotEqual(keyAsStringExpr, Expression.Constant(string.Empty, typeof(string)))
				);

				Expression convertedKey = ConvertStringExpressionToTargetType(keyAsStringExpr, nonNullKeyType);
				if (lKeyExpr.Type != nonNullKeyType)
				{
					convertedKey = Expression.Convert(convertedKey, lKeyExpr.Type);
				}

				predicateBody = Expression.AndAlso(hasValueCond, Expression.Equal(lKeyExpr, convertedKey));
			}

			var whereLambda = Expression.Lambda(predicateBody, lParam);
			var whereCall = Expression.Call(QueryableWhereMethod.MakeGenericMethod(lookupEntityType), lookupRootExpr, whereLambda);

			Expression lDisplayExpr = BuildPathExpression(lParam, lParam, lookupDisplayProperty);
			Expression lDisplayAsStringExpr =
				lDisplayExpr.Type == typeof(string) ? lDisplayExpr : CoerceToSlotType(lDisplayExpr, typeof(string));

			var selectLambda = Expression.Lambda(lDisplayAsStringExpr, lParam);
			var selectCall = Expression.Call(
				QueryableSelectMethod.MakeGenericMethod(lookupEntityType, typeof(string)),
				whereCall,
				selectLambda
			);

			return Expression.Call(QueryableFirstOrDefaultMethod.MakeGenericMethod(typeof(string)), selectCall);
		}

		private static DbContext ResolveSharedContext(
			IServiceProvider serviceProvider,
			IQueryable originalRoot,
			IQueryable rootQuery,
			Type entityType
		)
		{
			var tried = new List<string>();

			foreach (var (source, candidate) in EnumerateContextCandidates(serviceProvider, originalRoot, rootQuery))
			{
				if (candidate == null)
				{
					tried.Add($"{source}: none");
					continue;
				}

				if (SharesProvider(candidate, rootQuery, entityType))
					return candidate;

				tried.Add($"{source}: {candidate.GetType().Name} (provider mismatch or entity not in model)");
			}

			throw new InvalidOperationException(
				$"Could not resolve the DbContext backing the root query for '{entityType.Name}'. "
					+ $"Root query type: {originalRoot.GetType().Name}; provider: {rootQuery.Provider.GetType().Name}. "
					+ $"Tried -> {string.Join("; ", tried)}."
			);
		}

		private static IEnumerable<(string Source, DbContext? Context)> EnumerateContextCandidates(
			IServiceProvider serviceProvider,
			IQueryable originalRoot,
			IQueryable rootQuery
		)
		{
			yield return ("DbSet infrastructure", TryGetContextFromDbSet(originalRoot));
			yield return ("EF internals", TryExtractDbContext(rootQuery));

			foreach (var ctx in serviceProvider.GetServices<DbContext>())
				yield return ("DI GetServices<DbContext>", ctx);
		}

		private static DbContext? TryGetContextFromDbSet(IQueryable query)
		{
			try
			{
				if (query is Microsoft.EntityFrameworkCore.Infrastructure.IInfrastructure<IServiceProvider> infra)
					return infra.Instance.GetService<Microsoft.EntityFrameworkCore.Infrastructure.ICurrentDbContext>()?.Context;
			}
			catch { }

			return null;
		}

		private static bool SharesProvider(DbContext context, IQueryable rootQuery, Type entityType)
		{
			if (context.Model.FindEntityType(entityType) == null)
				return false;

			var set = (IQueryable?)DbContextSetMethod.MakeGenericMethod(entityType).Invoke(context, null);
			return set != null && ReferenceEquals(set.Provider, rootQuery.Provider);
		}

		private static DbContext? TryExtractDbContext(IQueryable query)
		{
			try
			{
				const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;

				var provider = query.Provider;
				var compiler = provider.GetType().GetField("_queryCompiler", flags)?.GetValue(provider);
				var factory = compiler?.GetType().GetField("_queryContextFactory", flags)?.GetValue(compiler);
				if (factory == null)
					return null;

				var dependencies = factory.GetType().GetProperty("Dependencies", flags)?.GetValue(factory);
				var current = dependencies?.GetType().GetProperty("CurrentContext", flags)?.GetValue(dependencies);

				return (current as Microsoft.EntityFrameworkCore.Infrastructure.ICurrentDbContext)?.Context;
			}
			catch
			{
				return null;
			}
		}

		private static Expression ConvertStringExpressionToTargetType(Expression strExpr, Type targetType)
		{
			if (targetType == typeof(int))
				return Expression.Call(ConvertToInt32Method, strExpr);
			if (targetType == typeof(long))
				return Expression.Call(ConvertToInt64Method, strExpr);
			if (targetType == typeof(short))
				return Expression.Call(ConvertToInt16Method, strExpr);
			if (targetType == typeof(decimal))
				return Expression.Call(ConvertToDecimalMethod, strExpr);
			if (targetType == typeof(Guid))
				return Expression.Call(GuidParseMethod, strExpr);

			throw new InvalidOperationException($"Unsupported lookup key type '{targetType.Name}'.");
		}

		private static object? ConvertLiteral(string raw, Type targetType)
		{
			if (targetType == typeof(string))
				return raw;
			if (targetType == typeof(bool))
				return bool.Parse(raw);
			if (targetType == typeof(int))
				return int.Parse(raw, CultureInfo.InvariantCulture);
			if (targetType == typeof(long))
				return long.Parse(raw, CultureInfo.InvariantCulture);
			if (targetType == typeof(decimal))
				return decimal.Parse(raw, CultureInfo.InvariantCulture);
			if (targetType == typeof(double))
				return double.Parse(raw, CultureInfo.InvariantCulture);
			if (targetType == typeof(DateTime))
				return DateTime.Parse(raw, CultureInfo.InvariantCulture);
			if (targetType == typeof(DateOnly))
				return DateOnly.Parse(raw, CultureInfo.InvariantCulture);
			if (targetType == typeof(Guid))
				return Guid.Parse(raw);
			if (targetType.IsEnum)
				return Enum.Parse(targetType, raw, ignoreCase: true);
			return Convert.ChangeType(raw, targetType, CultureInfo.InvariantCulture);
		}

		private static Type GetCollectionElementType(Type collectionType)
		{
			if (collectionType.IsGenericType)
				return collectionType.GetGenericArguments()[0];

			var enumIface = collectionType
				.GetInterfaces()
				.FirstOrDefault(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IEnumerable<>));

			return enumIface?.GetGenericArguments()[0]
				?? throw new InvalidOperationException($"Cannot determine element type of '{collectionType.Name}'.");
		}

		private sealed class DbContextHolder
		{
			public DbContextHolder(DbContext context) => Context = context;

			public DbContext Context { get; }
		}

		private sealed class SqlJoinAggBucket
		{
			public decimal M0 { get; set; }
			public decimal M1 { get; set; }
			public decimal M2 { get; set; }
			public decimal M3 { get; set; }
			public decimal M4 { get; set; }
			public decimal M5 { get; set; }
			public decimal M6 { get; set; }
			public decimal M7 { get; set; }
		}
	}
}
