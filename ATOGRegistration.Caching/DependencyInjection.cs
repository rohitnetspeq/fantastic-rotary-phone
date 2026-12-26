using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ATOGRegistration.Caching.Services;

namespace ATOGRegistration.Caching
{
    public static class DependencyInjection
    {
        /// <summary>
        /// Registers ICacheService. Settings: section "Caching" (<see cref="CachingOptions"/>);
        /// "Caching:Provider" chooses InMemory (default) or Redis.
        /// </summary>
        public static IServiceCollection AddCaching(this IServiceCollection services, IConfiguration configuration)
        {
            var options = configuration.GetSection(CachingOptions.Section).Get<CachingOptions>() ?? new CachingOptions();
            return services.AddCaching(options);
        }

        /// <summary>Registers ICacheService with explicit settings (e.g. tests).</summary>
        public static IServiceCollection AddCaching(this IServiceCollection services, CachingOptions options)
        {
            services.AddLogging();
            services.Configure<CachingOptions>(o =>
            {
                o.Provider = options.Provider;
                o.DefaultExpirationMinutes = options.DefaultExpirationMinutes;
                o.VersionKeyExpirationHours = options.VersionKeyExpirationHours;
                o.Redis = options.Redis;
            });

            switch (options.Provider)
            {
                case CacheProvider.Redis:
                    if (string.IsNullOrWhiteSpace(options.Redis.ConnectionString))
                        throw new InvalidOperationException("Caching:Provider is Redis but Caching:Redis:ConnectionString is empty.");

                    services.AddStackExchangeRedisCache(redis =>
                    {
                        redis.Configuration = options.Redis.ConnectionString;
                        redis.InstanceName = options.Redis.InstanceName;
                    });
                    services.AddSingleton<ICacheService, RedisCacheService>();
                    break;

                case CacheProvider.InMemory:
                    services.AddMemoryCache();
                    services.AddSingleton<ICacheService, MemoryCacheService>();
                    break;

                default:
                    throw new InvalidOperationException($"Unknown Caching:Provider '{options.Provider}'.");
            }

            return services;
        }
    }
}
