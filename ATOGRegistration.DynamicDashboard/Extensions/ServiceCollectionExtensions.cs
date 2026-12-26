using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using ATOGRegistration.DynamicDashboard.Contracts;
using ATOGRegistration.DynamicDashboard.Controllers.API;
using ATOGRegistration.DynamicDashboard.Data;
using ATOGRegistration.DynamicDashboard.Services;
using ATOGRegistration.DynamicDashboard.Services.Interfaces;

namespace ATOGRegistration.DynamicDashboard.Extensions
{
	public static class ServiceCollectionExtensions
	{
		public static IServiceCollection AddDynamicDashboard(
			this IServiceCollection services,
			IConfiguration configuration,
			Action<DynamicDashboardBuilder> configure
		)
		{
			ArgumentNullException.ThrowIfNull(services);
			ArgumentNullException.ThrowIfNull(configuration);
			ArgumentNullException.ThrowIfNull(configure);

			var connectionString = configuration.GetConnectionString("DefaultConnection");

			if (string.IsNullOrWhiteSpace(connectionString))
			{
				throw new InvalidOperationException("Connection string 'DefaultConnection' is not configured.");
			}

			services.AddDbContext<DynamicDashboardDbContext>(options =>
			{
				options.UseSqlServer(connectionString, sql => sql.MigrationsHistoryTable("__DynamicDashboardMigrations"));

				options.EnableSensitiveDataLogging();
				options.LogTo(
					Console.WriteLine,
					new[] { CoreEventId.QueryCompilationStarting, RelationalEventId.CommandExecuted },
					LogLevel.Debug
				);
			});

			var builder = new DynamicDashboardBuilder(services);
			configure(builder);

			services.TryAddSingleton<IDomainCatalogRegistry>(_ =>
			{
				var catalog = new DomainCatalogRegistry();
				builder.ApplyTo(catalog);
				return catalog;
			});

            services.AddScoped<DrillDownConfigurationValidator>();
            services.AddScoped<DrillDownResolver>();
            services.AddScoped<DashboardFilterConfigurationValidator>();
            services.AddScoped<IDataProviderService, DataProviderService>();
            services.AddScoped<IDashboardService, DashboardService>();
            services.AddScoped<IWidgetService, WidgetService>();
			services.AddControllers().AddApplicationPart(typeof(DashboardController).Assembly);

			services.AddHttpContextAccessor();
			services.AddScoped<ICurrentUserContext, HttpContextCurrentUserContext>();
			services.TryAddScoped<IDynamicDashboardScopePolicy, DefaultDynamicDashboardScopePolicy>();

			services.AddScoped<IDataProviderService, DataProviderService>();
			services.AddScoped<IDashboardService, DashboardService>();
			services.AddScoped<IWidgetService, WidgetService>();

			services.AddSingleton<IDynamicDatasetCompiler, DynamicDatasetCompiler>();
			services.AddSingleton<IDataSourceRegistry, DynamicDataSourceRegistry>();
			services.AddScoped<IDatasetDefinitionService, DatasetDefinitionService>();

			services.AddScoped<IReportAccessService, ReportAccessService>();
			services.AddScoped<IReportDefinitionService, ReportDefinitionService>();
			services.AddScoped<IReportExecutionService, ReportExecutionService>();

			return services;
		}

		// Optional single-DbContext convenience overload
		public static IServiceCollection AddDynamicDashboard<TDbContext>(
			this IServiceCollection services,
			IConfiguration configuration,
			string modulePrefix = "APP",
			string moduleDisplayName = "Application",
			int maxNavigationDepth = 3
		)
			where TDbContext : DbContext
		{
			return services.AddDynamicDashboard(
				configuration,
				builder => builder.AddDbContext<TDbContext>(modulePrefix, moduleDisplayName, maxNavigationDepth)
			);
		}
	}
}
