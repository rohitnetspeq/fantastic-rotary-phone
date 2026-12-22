namespace ATOGRegistration.Caching
{
    public enum CacheProvider
    {
        /// <summary>Process-local cache. Each API instance has its own copy; fine for a single server.</summary>
        InMemory,

        /// <summary>Shared Redis cache (StackExchange.Redis). Needed once the API runs on more than one server.</summary>
        Redis
    }

    /// <summary>Configuration section "Caching".</summary>
    public class CachingOptions
    {
        public const string Section = "Caching";

        public CacheProvider Provider { get; set; } = CacheProvider.InMemory;

        /// <summary>Used by SetAsync when no expiration is passed.</summary>
        public int DefaultExpirationMinutes { get; set; } = 30;

        /// <summary>Lifetime of the version keys used by InvalidateCacheByVersionAsync.</summary>
        public int VersionKeyExpirationHours { get; set; } = 24;

        public RedisCacheSettings Redis { get; set; } = new();
    }

    /// <summary>"Caching:Redis": only read when Provider is Redis.</summary>
    public class RedisCacheSettings
    {
        /// <summary>StackExchange.Redis configuration string, e.g. "host:6379,user=...,password=...,abortConnect=false".</summary>
        public string ConnectionString { get; set; } = "";

        /// <summary>Prefix for every key, so several applications can share one Redis server.</summary>
        public string InstanceName { get; set; } = "RedisTMP_";
    }
}
