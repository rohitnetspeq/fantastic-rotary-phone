using Microsoft.EntityFrameworkCore;
using ATOGRegistration.DynamicDashboard.Contracts.DTOs.DynamicReport;

namespace ATOGRegistration.DynamicDashboard.Contracts
{
	public interface IDomainCatalogRegistry
	{
		void RegisterDbContext<TDbContext>(
			string modulePrefix,
			string? moduleDisplayName = null,
			Func<Type, bool>? entityFilter = null,
			int maxNavigationDepth = 3
		)
			where TDbContext : DbContext;

		IReadOnlyCollection<DomainRootDescriptor> GetRegisteredRoots(IServiceProvider serviceProvider);
		DomainRootDescriptor GetRootDescriptor(IServiceProvider serviceProvider, string rootKey);
		Type GetRootEntityType(IServiceProvider serviceProvider, string rootKey);
		IReadOnlyList<string> GetRootPrimaryKeyPropertyNames(IServiceProvider serviceProvider, string rootKey);
		IQueryable CreateRootQuery(IServiceProvider serviceProvider, string rootKey);
		IQueryable<TEntity> CreateRootQuery<TEntity>(IServiceProvider serviceProvider, string rootKey)
			where TEntity : class;

		/// <summary>
		/// Creates an <see cref="IQueryable"/> backed by the unified cross-module read-only DbContext
		/// so joins across independent module DbContexts execute in a single SQL query.
		/// </summary>
		IQueryable CreateUnifiedQuery(IServiceProvider serviceProvider, string rootKey);
	}
}
