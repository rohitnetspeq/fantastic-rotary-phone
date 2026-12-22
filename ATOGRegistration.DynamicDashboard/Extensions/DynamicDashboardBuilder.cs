using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using ATOGRegistration.DynamicDashboard.Services;

namespace ATOGRegistration.DynamicDashboard.Extensions
{
	public sealed class DynamicDashboardBuilder
	{
		private readonly IServiceCollection _services;
		private readonly List<Action<DomainCatalogRegistry>> _registrations = new();

		internal DynamicDashboardBuilder(IServiceCollection services)
		{
			_services = services;
		}

		public DynamicDashboardBuilder AddDbContext<TDbContext>(string modulePrefix, string moduleDisplayName, int maxNavigationDepth = 3)
			where TDbContext : DbContext
		{
			AttachJsonFunctionsExtension<TDbContext>();

			_registrations.Add(catalog =>
			{
				catalog.RegisterDbContext<TDbContext>(
					modulePrefix: modulePrefix,
					moduleDisplayName: moduleDisplayName,
					maxNavigationDepth: maxNavigationDepth
				);
			});

			return this;
		}

		internal void ApplyTo(DomainCatalogRegistry catalog)
		{
			foreach (var register in _registrations)
			{
				register(catalog);
			}
		}

		private void AttachJsonFunctionsExtension<TDbContext>()
			where TDbContext : DbContext
		{
			var existing = _services.LastOrDefault(d => d.ServiceType == typeof(DbContextOptions<TDbContext>));

			if (existing?.ImplementationFactory != null)
			{
				var originalFactory = existing.ImplementationFactory;
				_services.Remove(existing);

				_services.Add(
					new ServiceDescriptor(
						typeof(DbContextOptions<TDbContext>),
						sp =>
						{
							var options = (DbContextOptions<TDbContext>)originalFactory(sp);
							return AddExtensionToOptions(options);
						},
						existing.Lifetime
					)
				);
			}
			else if (existing?.ImplementationInstance is DbContextOptions<TDbContext> instanceOptions)
			{
				_services.Remove(existing);
				_services.Add(new ServiceDescriptor(typeof(DbContextOptions<TDbContext>), AddExtensionToOptions(instanceOptions)));
			}
			else
			{
				_services.Configure<DbContextOptions<TDbContext>>(options =>
				{
					((IDbContextOptionsBuilderInfrastructure)new DbContextOptionsBuilder<TDbContext>(options)).AddOrUpdateExtension(
						new DynamicReportingDbContextExtension()
					);
				});
			}
		}

		private static DbContextOptions<TDbContext> AddExtensionToOptions<TDbContext>(DbContextOptions<TDbContext> options)
			where TDbContext : DbContext
		{
			var builder = new DbContextOptionsBuilder<TDbContext>(options);
			((IDbContextOptionsBuilderInfrastructure)builder).AddOrUpdateExtension(new DynamicReportingDbContextExtension());
			return builder.Options;
		}
	}
}
