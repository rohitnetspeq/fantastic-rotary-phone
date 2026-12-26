using System.Linq.Expressions;
using System.Reflection;
using ATOGRegistration.DynamicDashboard.Services.Interfaces;

namespace ATOGRegistration.DynamicDashboard.Services;

internal sealed class DefaultDynamicDashboardScopePolicy : IDynamicDashboardScopePolicy
{
	private static readonly MethodInfo WhereMethod = typeof(Queryable).GetMethods()
		.Single(m => m.Name == nameof(Queryable.Where) && m.IsGenericMethodDefinition && m.GetParameters().Length == 2 &&
			m.GetParameters()[1].ParameterType.GetGenericArguments()[0].GetGenericArguments().Length == 2);

	public Task<IQueryable> ApplyAsync(IQueryable rootQuery, string domainRootKey, CancellationToken cancellationToken = default)
	{
		var entityType = rootQuery.ElementType;
		var parameter = Expression.Parameter(entityType, "row");
		var predicate = Expression.Lambda(Expression.Constant(false), parameter);
		var where = WhereMethod.MakeGenericMethod(entityType);
		return Task.FromResult((IQueryable)where.Invoke(null, new object[] { rootQuery, predicate })!);
	}
}
