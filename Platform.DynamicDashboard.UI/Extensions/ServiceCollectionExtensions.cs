using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Platform.DynamicDashboard.UI.Configurations;
using Platform.DynamicDashboard.UI.Controllers;
using Platform.DynamicDashboard.UI.Services;
using Platform.DynamicDashboard.UI.Services.Abstractions;

namespace Platform.DynamicDashboard.UI.Extensions
{
    public static class ServiceCollectionExtensions
    {
        public static IServiceCollection AddDynamicDashboardUi(this IServiceCollection services, IConfiguration configuration)
        {
            ArgumentNullException.ThrowIfNull(services);
            ArgumentNullException.ThrowIfNull(configuration);

            services.Configure<DynamicDashboardUIOptions>(
                configuration.GetSection("DynamicDashboard"));

            services.AddScoped<IAccessSubjectProvider, AccessSubjectProvider>();

            services.AddScoped<IDashboardApiClient, DashboardApiClient>();
            services.AddScoped<IWidgetApiClient, WidgetApiClient>();
            services.AddScoped<IDataProviderApiClient, DataProviderApiClient>();
            services.AddScoped<IExportService, ExportService>();

            services.AddScoped<IReportApiClient, ReportApiClient>();
            services.AddScoped<IDatasetApiClient, DatasetApiClient>();

            services.AddControllersWithViews()
                .AddApplicationPart(typeof(DashboardController).Assembly);

            return services;
        }
    }
}
