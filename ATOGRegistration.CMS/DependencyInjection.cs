using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ATOGRegistration.CMS.Data;
using ATOGRegistration.CMS.Interfaces;
using ATOGRegistration.CMS.Services;

namespace ATOGRegistration.CMS
{
    public static class DependencyInjection
    {
        public static IServiceCollection AddCms(this IServiceCollection services, IConfiguration configuration)
        {
            ArgumentNullException.ThrowIfNull(services);
            ArgumentNullException.ThrowIfNull(configuration);

            var connectionString = configuration.GetConnectionString("Cms")
                ?? configuration.GetConnectionString("DefaultConnection");
            if (string.IsNullOrWhiteSpace(connectionString))
                throw new InvalidOperationException("Neither Cms nor DefaultConnection connection string was configured.");

            return services.AddCms(options => ConfigureDatabase(options, connectionString));
        }

        public static IServiceCollection AddCms(this IServiceCollection services, Action<DbContextOptionsBuilder> configureDatabase)
        {
            ArgumentNullException.ThrowIfNull(services);
            ArgumentNullException.ThrowIfNull(configureDatabase);
            services.AddDbContext<CmsDbContext>(configureDatabase);
            services.AddScoped<IWebsitePolicyService, WebsitePolicyService>();
            services.AddScoped<ILandingSectionService, LandingSectionService>();
            services.AddScoped<ILandingAssetService, LandingAssetService>();
            return services;
        }

        internal static void ConfigureDatabase(DbContextOptionsBuilder options, string connectionString)
        {
            options.UseSqlServer(connectionString, sql => sql.MigrationsHistoryTable("__CmsMigrations", "dbo"));
        }
    }
}
