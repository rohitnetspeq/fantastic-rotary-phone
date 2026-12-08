namespace ATOGRegistration.DynamicDashboard.Services.Interfaces;

/// <summary>
/// Applies the host application's row visibility policy to a dataset root query.
/// Implementations resolve the current user and apply scope before projection.
/// </summary>
public interface IDynamicDashboardScopePolicy
{
	Task<IQueryable> ApplyAsync(
		IQueryable rootQuery,
		string domainRootKey,
		CancellationToken cancellationToken = default);
}
