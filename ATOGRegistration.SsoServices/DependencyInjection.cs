using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ATOGRegistration.SsoServices.Data;
using ATOGRegistration.SsoServices.Interfaces;
using ATOGRegistration.SsoServices.Services;

namespace ATOGRegistration.SsoServices
{
    public static class DependencyInjection
    {
        /// <summary>
        /// Registers the sign-on server's service APIs (section "SsoServices", <see cref="SsoServicesOptions"/>):
        /// ISsoNotificationQueue for notifications. The sending runs in the host that calls <see cref="AddSsoServicesWorkers"/>.
        /// With Notifications:Enabled and Statistics:Enabled false nothing is queued or sent, and nothing else changes.
        /// </summary>
        public static IServiceCollection AddSsoServices(this IServiceCollection services, IConfiguration configuration)
        {
            var connectionString = configuration.GetConnectionString("SsoServices")
                ?? configuration.GetConnectionString("DefaultConnection")
                ?? throw new InvalidOperationException("Neither SsoServices nor DefaultConnection connection string was found.");

            var options = Read(configuration);
            services.AddSsoServices(options, db => db.UseSqlServer(connectionString));
            return services;
        }

        /// <summary>Registers the module with explicit settings and database (e.g. tests).</summary>
        public static IServiceCollection AddSsoServices(this IServiceCollection services, SsoServicesOptions options, Action<DbContextOptionsBuilder> configureDatabase)
        {
            services.AddLogging();
            services.AddOptions<SsoServicesOptions>().Configure(o => Copy(options, o));
            services.AddDbContext<SsoServicesDbContext>(configureDatabase);
            services.AddHttpClient(SsoServiceApiClient.HttpClientName, client => client.Timeout = TimeSpan.FromSeconds(Math.Max(5, options.TimeoutSeconds)));
            services.AddScoped<SsoServiceApiClient>();
            services.AddScoped<ISsoNotificationQueue, SsoNotificationQueue>();
            return services;
        }

        /// <summary>
        /// The background sender of queued notifications and the statistics worker. Register them in one host process
        /// (e.g. the API); several instances are safe. Each does nothing while its part is turned off.
        /// </summary>
        public static IServiceCollection AddSsoServicesWorkers(this IServiceCollection services)
        {
            services.AddHostedService<SsoNotificationSender>();
            services.AddHostedService<SsoStatisticsWorker>();
            return services;
        }

        /// <summary>The counts sent by the statistics worker.</summary>
        public static IServiceCollection AddSsoStatisticsSource<TSource>(this IServiceCollection services)
            where TSource : class, ISsoStatisticsSource
        {
            services.AddScoped<ISsoStatisticsSource, TSource>();
            return services;
        }

        /// <summary>"SsoServices", with the client's address and credentials taken from CredentialsFrom where empty.</summary>
        public static SsoServicesOptions Read(IConfiguration configuration)
        {
            var options = configuration.GetSection(SsoServicesOptions.Section).Get<SsoServicesOptions>() ?? new SsoServicesOptions();
            if (!string.IsNullOrWhiteSpace(options.CredentialsFrom))
            {
                var from = configuration.GetSection(options.CredentialsFrom);
                options.Authority = Pick(options.Authority, from["Authority"]);
                options.ClientId = Pick(options.ClientId, from["ClientId"]);
                options.ClientSecret = Pick(options.ClientSecret, from["ClientSecret"]);
                options.TokenEndpoint = Pick(options.TokenEndpoint, from["TokenEndpoint"]);
            }
            return options;
        }

        private static string? Pick(string? value, string? fallback) => string.IsNullOrWhiteSpace(value) ? fallback : value;

        private static void Copy(SsoServicesOptions from, SsoServicesOptions to)
        {
            to.Authority = from.Authority;
            to.ApiBaseUrl = from.ApiBaseUrl;
            to.TokenEndpoint = from.TokenEndpoint;
            to.ClientId = from.ClientId;
            to.ClientSecret = from.ClientSecret;
            to.CredentialsFrom = from.CredentialsFrom;
            to.UseToken = from.UseToken;
            to.TimeoutSeconds = from.TimeoutSeconds;
            to.ClientName = from.ClientName;
            to.ServiceIds = new Dictionary<string, int>(from.ServiceIds, StringComparer.OrdinalIgnoreCase);
            to.Notifications = from.Notifications;
            to.Statistics = from.Statistics;
        }
    }
}
