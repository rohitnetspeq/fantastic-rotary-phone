using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ATOGRegistration.Caching.Services
{
    /// <summary>Shared cache on Redis, through the IDistributedCache registered by AddStackExchangeRedisCache.</summary>
    public class RedisCacheService : CacheServiceBase
    {
        private readonly IDistributedCache _cache;

        public RedisCacheService(IDistributedCache cache, IOptions<CachingOptions> options, ILogger<RedisCacheService> logger)
            : base(options, logger)
        {
            _cache = cache;
        }

        protected override Task<string?> ReadAsync(string key) => _cache.GetStringAsync(key);

        protected override Task WriteAsync(string key, string value, TimeSpan expiration)
            => _cache.SetStringAsync(key, value, new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = expiration });

        protected override Task DeleteAsync(string key) => _cache.RemoveAsync(key);
    }
}
