namespace ATOGRegistration.Caching
{
    /// <summary>
    /// Application cache. Values are stored as JSON with every provider, so a cached object is always a copy and
    /// behaves the same in memory and in Redis. Failures are logged and treated as a cache miss, never thrown.
    /// </summary>
    public interface ICacheService
    {
        Task<T?> GetAsync<T>(string key);
        Task SetAsync<T>(string key, T value, TimeSpan? expiration = null);
        Task RemoveAsync(string key);
        Task<bool> ExistsAsync(string key);

        /// <summary>
        /// Increments the cache version for a given prefix, invalidating all cached items with that prefix.
        /// Uses a version key strategy that works with Redis without requiring key enumeration.
        /// </summary>
        /// <param name="versionKeyPrefix">The prefix for the version key (e.g., "DashboardManageVersion:123")</param>
        Task InvalidateCacheByVersionAsync(string versionKeyPrefix);

        /// <summary>
        /// Gets the current cache version for a given prefix.
        /// Used to construct versioned cache keys that automatically invalidate when version increments.
        /// </summary>
        /// <param name="versionKeyPrefix">The prefix for the version key</param>
        /// <returns>The current version number</returns>
        Task<int> GetCacheVersionAsync(string versionKeyPrefix);

        /// <summary>
        /// Constructs a versioned cache key that includes the current version.
        /// When the version is incremented, previously cached items become inaccessible.
        /// </summary>
        /// <param name="baseKey">The base cache key</param>
        /// <param name="versionKeyPrefix">The prefix for retrieving the version</param>
        /// <returns>A versioned cache key</returns>
        Task<string> GetVersionedCacheKeyAsync(string baseKey, string versionKeyPrefix);
    }
}
