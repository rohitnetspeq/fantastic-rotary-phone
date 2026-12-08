using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ATOGRegistration.Caching.Services
{
    /// <summary>Process-local cache on IMemoryCache. Entries are lost on restart and not shared between servers.</summary>
    public class MemoryCacheService : CacheServiceBase
    {
        private readonly IMemoryCache _cache;

        public MemoryCacheService(IMemoryCache cache, IOptions<CachingOptions> options, ILogger<MemoryCacheService> logger)
            : base(options, logger)
        {
            _cache = cache;
        }

        // Namespaced so the keys cannot collide with other users of the shared IMemoryCache (e.g. the workflow module).
        private static string Key(string key) => "ATOGRegistration.Caching:" + key;

        protected override Task<string?> ReadAsync(string key)
            => Task.FromResult(_cache.TryGetValue(Key(key), out string? value) ? value : null);

        protected override Task WriteAsync(string key, string value, TimeSpan expiration)
        {
            _cache.Set(Key(key), value, new MemoryCacheEntryOptions { AbsoluteExpirationRelativeToNow = expiration });
            return Task.CompletedTask;
        }

        protected override Task DeleteAsync(string key)
        {
            _cache.Remove(Key(key));
            return Task.CompletedTask;
        }
    }
}
