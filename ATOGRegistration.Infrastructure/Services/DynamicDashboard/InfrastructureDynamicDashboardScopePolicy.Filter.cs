using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using ATOGRegistration.DynamicDashboard.Services.Interfaces;

namespace ATOGRegistration.Infrastructure.Services.DynamicDashboard
{
	public sealed partial class InfrastructureDynamicDashboardScopePolicy
	{
		public async Task<IQueryable> ApplyAsync(IQueryable rootQuery, string domainRootKey, CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(rootQuery);
			var apply = typeof(InfrastructureDynamicDashboardScopePolicy)
				.GetMethod(nameof(ApplyTypedAsync), BindingFlags.Instance | BindingFlags.NonPublic)!
				.MakeGenericMethod(rootQuery.ElementType);
			var task = (Task)apply.Invoke(this, new object[] { rootQuery, cancellationToken })!;
			await task.ConfigureAwait(false);
			return (IQueryable)task.GetType().GetProperty("Result")!.GetValue(task)!;
		}

		private async Task<IQueryable<TEntity>> ApplyTypedAsync<TEntity>(IQueryable<TEntity> query, CancellationToken cancellationToken)
			where TEntity : class
		{
			var scope = await GetCurrentUserScopeAsync(cancellationToken).ConfigureAwait(false);
			var levelRows = await _wfDb.utblWfJurisdictionLevels.AsNoTracking()
				.Select(level => new { level.Code, level.MasterCode })
				.ToListAsync(cancellationToken).ConfigureAwait(false);
			var levelKeys = levelRows.Select(level => (level.Code, level.MasterCode)).ToList();
			var config = BuildAutomaticConfiguration<TEntity>(levelKeys);
			IReadOnlyCollection<string> subjectIds = string.IsNullOrWhiteSpace(config.SubjectIdField)
				? Array.Empty<string>()
				: await GetScopedSubjectIdsAsync(scope, levelKeys, cancellationToken).ConfigureAwait(false);
			return ApplyScope(query, config, scope, subjectIds);
		}

		private static ScopeDefinition BuildAutomaticConfiguration<TEntity>(IReadOnlyCollection<(string Code, string MasterCode)> levelKeys) where TEntity : class
		{
			var properties = typeof(TEntity).GetProperties(BindingFlags.Public | BindingFlags.Instance);
			string? subjectField = null;
			foreach (var candidate in new[] { "SubjectId", "ApplicationId" })
			{
				if (properties.FirstOrDefault(p => string.Equals(p.Name, candidate, StringComparison.OrdinalIgnoreCase)) is { PropertyType: var type } prop && type == typeof(string))
				{
					subjectField = prop.Name;
					break;
				}
			}
			if (subjectField == null && typeof(TEntity).Name.Equals("utblFormBuilderApplication", StringComparison.OrdinalIgnoreCase))
				subjectField = properties.FirstOrDefault(p => p.Name.Equals("Id", StringComparison.OrdinalIgnoreCase) && p.PropertyType == typeof(string))?.Name;

			var mappings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			var dimensions = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
			{
				["District"] = ["DistrictID", "DistrictId"],
				["Block"] = ["BlockID", "BlockId"],
				["GPU"] = ["GPUID", "GpuId"],
				["Office"] = ["OfficeID", "OfficeId", "ProcessingOfficeId"],
				["Location"] = ["LocationID", "LocationId", "ProcessingLocationId"]
			};
			foreach (var (dimension, candidates) in dimensions)
			{
				var property = properties.FirstOrDefault(p => candidates.Contains(p.Name, StringComparer.OrdinalIgnoreCase));
				if (property != null)
					mappings[dimension] = property.Name;
			}

			foreach (var key in levelKeys.SelectMany(level => new[] { level.MasterCode, level.Code }).Distinct(StringComparer.OrdinalIgnoreCase))
			{
				if (string.IsNullOrWhiteSpace(key))
					continue;
				var normalizedCode = key.Trim();
				var candidates = new[] { normalizedCode, normalizedCode + "Id", normalizedCode + "ID" };
				var property = properties.FirstOrDefault(p => candidates.Contains(p.Name, StringComparer.OrdinalIgnoreCase));
				if (property != null)
					mappings[normalizedCode] = property.Name;
			}

			var hasDirectMappings = mappings.Count > 0;
			var strategy = subjectField != null
				? (hasDirectMappings ? "WorkflowOrDirectColumns" : "WorkflowJurisdiction")
				: (hasDirectMappings ? "DirectColumns" : "None");

			return new ScopeDefinition
			{
				Strategy = strategy,
				SubjectIdField = subjectField,
				FieldMappings = mappings
			};
		}

		private sealed class ScopeDefinition
		{
			public string Strategy { get; init; } = "None";
			public string? SubjectIdField { get; init; }
			public Dictionary<string, string> FieldMappings { get; init; } = new(StringComparer.OrdinalIgnoreCase);
		}

		private IQueryable<TEntity> ApplyScope<TEntity>(
			IQueryable<TEntity> query,
			ScopeDefinition config,
			UserDataScope scope,
			IReadOnlyCollection<string> scopedSubjectIds) where TEntity : class
		{
			ArgumentNullException.ThrowIfNull(query);
			ArgumentNullException.ThrowIfNull(scope);

			if (scope.AccessMode == DataScopeAccessMode.Unrestricted)
				return query;

			if (scope.AccessMode == DataScopeAccessMode.None)
				return query.Where(_ => false);

			var strategy = config.Strategy;
			const bool includeUnmapped = false;

			Expression<Func<TEntity, bool>>? directPredicate = BuildDirectColumnPredicate<TEntity>(config, scope, includeUnmapped);
			Expression<Func<TEntity, bool>>? workflowPredicate = BuildWorkflowJurisdictionPredicate<TEntity>(config, scopedSubjectIds);

			return strategy.ToLowerInvariant() switch
			{
			"none" => query.Where(_ => false),
				"workflowjurisdiction" => workflowPredicate != null ? query.Where(workflowPredicate) : query.Where(_ => false),
				"workflowordirectcolumns" => CombineOrElse(workflowPredicate, directPredicate) is { } combined
					? query.Where(combined)
					: query.Where(_ => false),
				_ => directPredicate != null ? query.Where(directPredicate) : query.Where(_ => false)
			};
		}

		private async Task<List<string>> GetScopedSubjectIdsAsync(UserDataScope scope, IReadOnlyCollection<(string Code, string MasterCode)> levelKeys, CancellationToken cancellationToken)
		{
			var allowedValueIds = scope.Grants.TryGetValue("JurisdictionValue", out var values)
				? values.Select(value => long.TryParse(value, out var id) ? (long?)id : null).Where(id => id.HasValue).Select(id => id!.Value).Distinct().ToList()
				: new List<long>();
			var instances = _wfDb.utblWfInstances.AsNoTracking();
			Expression<Func<ATOGRegistration.Workflow.Models.Entities.utblWfInstance, bool>>? jurisdictionPredicate = null;
			if (allowedValueIds.Count > 0)
			{
				jurisdictionPredicate = instance => _wfDb.utblWfInstanceJurisdictions.AsNoTracking()
					.Any(jurisdiction => jurisdiction.InstanceId == instance.Id && allowedValueIds.Contains(jurisdiction.ValueId));
			}

			var directConfig = BuildAutomaticConfiguration<ATOGRegistration.Workflow.Models.Entities.utblWfInstance>(levelKeys);
			var directPredicate = BuildDirectColumnPredicate<ATOGRegistration.Workflow.Models.Entities.utblWfInstance>(directConfig, scope, includeUnmapped: false);
			var combinedPredicate = CombineOrElse(jurisdictionPredicate, directPredicate);
			if (combinedPredicate == null)
				return new List<string>();
			instances = instances.Where(combinedPredicate);

			return await instances.Select(instance => instance.SubjectId).Where(subjectId => subjectId != null)
				.Distinct().ToListAsync(cancellationToken).ConfigureAwait(false);
		}

		private Expression<Func<TEntity, bool>>? BuildDirectColumnPredicate<TEntity>(
			ScopeDefinition config,
			UserDataScope scope,
			bool includeUnmapped) where TEntity : class
		{
			if (config.FieldMappings == null || config.FieldMappings.Count == 0)
				return null;

			var param = Expression.Parameter(typeof(TEntity), "e");
			Expression? combinedOr = null;

			foreach (var (dimension, propertyOrFieldKey) in config.FieldMappings)
			{
				if (!scope.Grants.TryGetValue(dimension, out var allowedStrings) || allowedStrings.Count == 0)
					continue;

				var prop = FindPropertyCaseInsensitive(typeof(TEntity), propertyOrFieldKey);
				if (prop == null)
					continue;

				var dimPredicate = BuildPropertyMatchExpression(param, prop, allowedStrings, includeUnmapped);
				if (dimPredicate != null)
				{
					combinedOr = combinedOr == null ? dimPredicate : Expression.OrElse(combinedOr, dimPredicate);
				}
			}

			if (combinedOr == null)
				return null;

			return Expression.Lambda<Func<TEntity, bool>>(combinedOr, param);
		}

		private static Expression<Func<TEntity, bool>>? BuildWorkflowJurisdictionPredicate<TEntity>(
			ScopeDefinition config,
			IReadOnlyCollection<string> subjectIds) where TEntity : class
		{
			var subjectFieldName = string.IsNullOrWhiteSpace(config.SubjectIdField) ? "Id" : config.SubjectIdField.Trim();
			var subjectProp = FindPropertyCaseInsensitive(typeof(TEntity), subjectFieldName);
			if (subjectProp == null || subjectProp.PropertyType != typeof(string))
				return null;

			var param = Expression.Parameter(typeof(TEntity), "e");
			var subjectAccess = Expression.Property(param, subjectProp);
			var contains = typeof(Enumerable).GetMethods(BindingFlags.Public | BindingFlags.Static)
				.Single(method => method.Name == nameof(Enumerable.Contains) && method.GetParameters().Length == 2)
				.MakeGenericMethod(typeof(string));
			var body = Expression.Call(contains, Expression.Constant(subjectIds), subjectAccess);
			return Expression.Lambda<Func<TEntity, bool>>(body, param);
		}

		private static Expression? BuildPropertyMatchExpression(
			ParameterExpression param,
			PropertyInfo prop,
			IReadOnlySet<string> allowedValues,
			bool includeUnmapped)
		{
			var underlyingType = Nullable.GetUnderlyingType(prop.PropertyType) ?? prop.PropertyType;
			var propExpr = Expression.Property(param, prop);

			Expression? matchExpr = null;

			if (underlyingType == typeof(long))
			{
				var ids = allowedValues.Select(s => long.TryParse(s, out var v) ? (long?)v : null)
					.Where(v => v.HasValue).Select(v => v!.Value).Distinct().ToList();
				if (ids.Count > 0)
				{
					var typedList = prop.PropertyType == typeof(long?)
						? (System.Collections.IEnumerable)ids.Select(x => (long?)x).ToList()
						: ids;
					matchExpr = BuildContainsExpression(propExpr, prop.PropertyType, typedList);
				}
			}
			else if (underlyingType == typeof(int))
			{
				var ids = allowedValues.Select(s => int.TryParse(s, out var v) ? (int?)v : null)
					.Where(v => v.HasValue).Select(v => v!.Value).Distinct().ToList();
				if (ids.Count > 0)
				{
					var typedList = prop.PropertyType == typeof(int?)
						? (System.Collections.IEnumerable)ids.Select(x => (int?)x).ToList()
						: ids;
					matchExpr = BuildContainsExpression(propExpr, prop.PropertyType, typedList);
				}
			}
			else if (underlyingType == typeof(string))
			{
				var strList = allowedValues.Where(s => !string.IsNullOrWhiteSpace(s)).Distinct().ToList();
				if (strList.Count > 0)
				{
					matchExpr = BuildContainsExpression(propExpr, typeof(string), strList);
				}
			}

			if (matchExpr == null)
				return null;

			if (includeUnmapped && (prop.PropertyType == typeof(string) || Nullable.GetUnderlyingType(prop.PropertyType) != null))
			{
				var isNull = Expression.Equal(propExpr, Expression.Constant(null, prop.PropertyType));
				matchExpr = Expression.OrElse(matchExpr, isNull);
			}

			return matchExpr;
		}

		private static Expression BuildContainsExpression(
			Expression memberExpr,
			Type memberType,
			System.Collections.IEnumerable values)
		{
			// Construct a strongly typed List<T> so EF Core parameterizes it as IN (@p0, @p1, ...)
			var listType = typeof(List<>).MakeGenericType(memberType);
			var listInstance = (System.Collections.IList)Activator.CreateInstance(listType)!;
			foreach (var item in values)
				listInstance.Add(item);

			var containsMethod = listType.GetMethod(nameof(List<object>.Contains), new[] { memberType })!;
			return Expression.Call(Expression.Constant(listInstance, listType), containsMethod, memberExpr);
		}

		private static PropertyInfo? FindPropertyCaseInsensitive(Type type, string name)
		{
			if (string.IsNullOrWhiteSpace(name))
				return null;

			// Support simple or trailing-segment names like "DistrictID" or "Application.DistrictID"
			var candidate = name.Contains('.') ? name.Split('.').Last() : name;
			return type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
				.FirstOrDefault(p => string.Equals(p.Name, candidate, StringComparison.OrdinalIgnoreCase));
		}

		private static Expression<Func<TEntity, bool>>? CombineOrElse<TEntity>(
			Expression<Func<TEntity, bool>>? left,
			Expression<Func<TEntity, bool>>? right)
		{
			if (left == null) return right;
			if (right == null) return left;

			var param = Expression.Parameter(typeof(TEntity), "e");
			var leftBody = ReplaceParameter(left.Body, left.Parameters[0], param);
			var rightBody = ReplaceParameter(right.Body, right.Parameters[0], param);
			return Expression.Lambda<Func<TEntity, bool>>(Expression.OrElse(leftBody, rightBody), param);
		}

		private static Expression ReplaceParameter(Expression body, ParameterExpression source, ParameterExpression target)
			=> new ParameterReplacer(source, target).Visit(body)!;

		private sealed class ParameterReplacer : ExpressionVisitor
		{
			private readonly ParameterExpression _source;
			private readonly ParameterExpression _target;

			public ParameterReplacer(ParameterExpression source, ParameterExpression target)
			{
				_source = source;
				_target = target;
			}

			protected override Expression VisitParameter(ParameterExpression node)
				=> node == _source ? _target : base.VisitParameter(node);
		}
	}
}
