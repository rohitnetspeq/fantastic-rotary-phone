using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ATOGRegistration.Caching.Services
{
    /// <summary>
    /// Shared behaviour of all providers: JSON serialization, default expiration, error handling and the version-key
    /// invalidation scheme. A provider only stores and reads strings.
    /// </summary>
    public abstract class CacheServiceBase : ICacheService
    {
        private readonly CachingOptions _options;
        protected readonly ILogger Logger;

        protected CacheServiceBase(IOptions<CachingOptions> options, ILogger logger)
        {
            _options = options.Value;
            Logger = logger;
        }

        protected abstract Task<string?> ReadAsync(string key);
        protected abstract Task WriteAsync(string key, string value, TimeSpan expiration);
        protected abstract Task DeleteAsync(string key);

        public async Task<T?> GetAsync<T>(string key)
        {
            try
            {
                var cachedData = await ReadAsync(key);

                if (string.IsNullOrEmpty(cachedData))
                    return default;

                return JsonSerializer.Deserialize<T>(cachedData);
            }
            catch (Exception ex)
            {
                Logger.LogError(ex, "Error getting cache key: {Key}", key);
                return default;
            }
        }

        public async Task SetAsync<T>(string key, T value, TimeSpan? expiration = null)
        {
            try
            {
                var serializedData = JsonSerializer.Serialize(value);
                await WriteAsync(key, serializedData, expiration ?? TimeSpan.FromMinutes(_options.DefaultExpirationMinutes));
            }
            catch (Exception ex)
            {
                Logger.LogError(ex, "Error setting cache key: {Key}", key);
            }
        }

        public async Task RemoveAsync(string key)
        {
            try
            {
                await DeleteAsync(key);
            }
            catch (Exception ex)
            {
                Logger.LogError(ex, "Error removing cache key: {Key}", key);
            }
        }

        public async Task<bool> ExistsAsync(string key)
        {
            try
            {
                return !string.IsNullOrEmpty(await ReadAsync(key));
            }
            catch (Exception ex)
            {
                Logger.LogError(ex, "Error checking cache key existence: {Key}", key);
                return false;
            }
        }

        public async Task InvalidateCacheByVersionAsync(string versionKeyPrefix)
        {
            var versionKey = VersionKey(versionKeyPrefix);
            var currentVersion = await GetAsync<int?>(versionKey);
            var nextVersion = (currentVersion ?? 0) + 1;

            await SetAsync(versionKey, nextVersion, TimeSpan.FromHours(_options.VersionKeyExpirationHours));
            Logger.LogInformation("Cache invalidated for prefix: {Prefix}, new version: {Version}", versionKeyPrefix, nextVersion);
        }

        public async Task<int> GetCacheVersionAsync(string versionKeyPrefix)
        {
            var version = await GetAsync<int?>(VersionKey(versionKeyPrefix));
            return version ?? 0;
        }

        public async Task<string> GetVersionedCacheKeyAsync(string baseKey, string versionKeyPrefix)
        {
            var version = await GetCacheVersionAsync(versionKeyPrefix);
            return $"{baseKey}:v{version}";
        }

        private static string VersionKey(string versionKeyPrefix) => $"{versionKeyPrefix}:version";
    }
}
