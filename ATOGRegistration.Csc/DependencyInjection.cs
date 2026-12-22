using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ATOGRegistration.Csc.Data;
using ATOGRegistration.Csc.Interfaces;
using ATOGRegistration.Csc.Services;

namespace ATOGRegistration.Csc
{
    public static class DependencyInjection
    {
        /// <summary>
        /// Registers the VLE service fee (section "Csc", <see cref="CscOptions"/>): ICscWalletService over the
        /// utblCsc* tables. The host registers its applications with <see cref="AddCscSubjectSource{TSource}"/>.
        /// With Csc:Enabled false nothing is charged and VLEs submit like citizens.
        /// </summary>
        public static IServiceCollection AddCsc(this IServiceCollection services, IConfiguration configuration)
        {
            var connectionString = configuration.GetConnectionString("Csc")
                ?? configuration.GetConnectionString("DefaultConnection")
                ?? throw new InvalidOperationException("Neither Csc nor DefaultConnection connection string was found.");

            services.Configure<CscOptions>(configuration.GetSection(CscOptions.Section));
            return services.AddCsc(db => db.UseSqlServer(connectionString));
        }

        /// <summary>Registers the module with an explicit database (e.g. tests); settings through IOptions&lt;CscOptions&gt;.</summary>
        public static IServiceCollection AddCsc(this IServiceCollection services, Action<DbContextOptionsBuilder> configureDatabase)
        {
            services.AddLogging();
            services.AddOptions<CscOptions>();
            services.AddDbContext<CscDbContext>(configureDatabase);
            services.AddHttpClient(CscWalletService.HttpClientName, client => client.Timeout = TimeSpan.FromSeconds(30));
            services.AddScoped<ICscWalletService, CscWalletService>();
            return services;
        }

        /// <summary>The background check of pending wallet payments (Csc:Worker); register it in one host (the API).</summary>
        public static IServiceCollection AddCscReconciliationWorker(this IServiceCollection services)
        {
            services.AddHostedService<CscReconciliationWorker>();
            return services;
        }

        public static IServiceCollection AddCscSubjectSource<TSource>(this IServiceCollection services)
            where TSource : class, ICscSubjectSource
        {
            services.AddScoped<ICscSubjectSource, TSource>();
            return services;
        }
    }
}
