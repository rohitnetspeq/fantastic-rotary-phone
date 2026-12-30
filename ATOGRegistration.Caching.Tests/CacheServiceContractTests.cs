using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ATOGRegistration.Caching.Services;

namespace ATOGRegistration.Caching.Tests
{
    /// <summary>
    /// Behaviour every provider must have. InMemory always runs; Redis runs only when the SDMIS_TEST_REDIS environment
    /// variable holds a StackExchange.Redis connection string (e.g. "host:6379,user=...,password=...,abortConnect=false").
    /// Each test uses its own key prefix so runs never interfere with each other or with application data.
    /// </summary>
    public class CacheServiceContractTests
    {
        private static string? RedisConnectionString => Environment.GetEnvironmentVariable("SDMIS_TEST_REDIS");

        public static IEnumerable<object[]> Providers()
        {
            yield return new object[] { CacheProvider.InMemory };
            if (!string.IsNullOrWhiteSpace(RedisConnectionString))
                yield return new object[] { CacheProvider.Redis };
        }

        private static ServiceProvider Build(CacheProvider provider) => new ServiceCollection().AddCaching(new CachingOptions
        {
            Provider = provider,
            Redis = new RedisCacheSettings { ConnectionString = RedisConnectionString ?? "", InstanceName = "SDMIS_Test_" }
        }).BuildServiceProvider();

        private readonly string _prefix = "sdmis-caching-tests:" + Guid.NewGuid().ToString("N") + ":";
        private string Key(string name) => _prefix + name;

        public record Sample(int Id, string Name, List<string> Tags);

        [Theory, MemberData(nameof(Providers))]
        public void Registers_the_configured_provider(CacheProvider provider)
        {
            using var sp = Build(provider);
            var cache = sp.GetRequiredService<ICacheService>();
            Assert.IsType(provider == CacheProvider.Redis ? typeof(RedisCacheService) : typeof(MemoryCacheService), cache);
        }

        [Theory, MemberData(nameof(Providers))]
        public async Task Set_then_get_round_trips_an_object(CacheProvider provider)
        {
            using var sp = Build(provider);
            var cache = sp.GetRequiredService<ICacheService>();

            await cache.SetAsync(Key("obj"), new Sample(7, "Gangtok", new() { "a", "b" }));
            var read = await cache.GetAsync<Sample>(Key("obj"));

            Assert.NotNull(read);
            Assert.Equal(7, read!.Id);
            Assert.Equal("Gangtok", read.Name);
            Assert.Equal(new[] { "a", "b" }, read.Tags);
        }

        [Theory, MemberData(nameof(Providers))]
        public async Task Cached_value_is_a_copy(CacheProvider provider)
        {
            using var sp = Build(provider);
            var cache = sp.GetRequiredService<ICacheService>();

            var value = new Sample(1, "x", new() { "a" });
            await cache.SetAsync(Key("copy"), value);
            value.Tags.Add("mutated");

            var read = await cache.GetAsync<Sample>(Key("copy"));
            Assert.Equal(new[] { "a" }, read!.Tags);
        }

        [Theory, MemberData(nameof(Providers))]
        public async Task Missing_key_returns_default(CacheProvider provider)
        {
            using var sp = Build(provider);
            var cache = sp.GetRequiredService<ICacheService>();

            Assert.Null(await cache.GetAsync<Sample>(Key("missing")));
            Assert.Equal(0, await cache.GetAsync<int>(Key("missing")));
            Assert.False(await cache.ExistsAsync(Key("missing")));
        }

        [Theory, MemberData(nameof(Providers))]
        public async Task Exists_and_remove(CacheProvider provider)
        {
            using var sp = Build(provider);
            var cache = sp.GetRequiredService<ICacheService>();

            await cache.SetAsync(Key("exists"), "hello");
            Assert.True(await cache.ExistsAsync(Key("exists")));

            await cache.RemoveAsync(Key("exists"));
            Assert.False(await cache.ExistsAsync(Key("exists")));
            Assert.Null(await cache.GetAsync<string>(Key("exists")));
        }

        [Theory, MemberData(nameof(Providers))]
        public async Task Overwrite_replaces_the_value(CacheProvider provider)
        {
            using var sp = Build(provider);
            var cache = sp.GetRequiredService<ICacheService>();

            await cache.SetAsync(Key("over"), "first");
            await cache.SetAsync(Key("over"), "second");
            Assert.Equal("second", await cache.GetAsync<string>(Key("over")));
        }

        [Theory, MemberData(nameof(Providers))]
        public async Task Entry_expires(CacheProvider provider)
        {
            using var sp = Build(provider);
            var cache = sp.GetRequiredService<ICacheService>();

            await cache.SetAsync(Key("short"), 42, TimeSpan.FromSeconds(1));
            Assert.Equal(42, await cache.GetAsync<int>(Key("short")));

            await Task.Delay(TimeSpan.FromSeconds(2));
            Assert.False(await cache.ExistsAsync(Key("short")));
        }

        [Theory, MemberData(nameof(Providers))]
        public async Task Version_invalidation_moves_to_a_new_key(CacheProvider provider)
        {
            using var sp = Build(provider);
            var cache = sp.GetRequiredService<ICacheService>();
            var versionPrefix = Key("Dashboard:1");

            Assert.Equal(0, await cache.GetCacheVersionAsync(versionPrefix));
            await cache.SetAsync(await cache.GetVersionedCacheKeyAsync(Key("list"), versionPrefix), "old");

            await cache.InvalidateCacheByVersionAsync(versionPrefix);
            await cache.InvalidateCacheByVersionAsync(versionPrefix);

            Assert.Equal(2, await cache.GetCacheVersionAsync(versionPrefix));
            var current = await cache.GetVersionedCacheKeyAsync(Key("list"), versionPrefix);
            Assert.Equal(Key("list") + ":v2", current);
            Assert.Null(await cache.GetAsync<string>(current));
        }

        [Fact]
        public async Task Unreachable_redis_is_a_cache_miss_not_an_exception()
        {
            using var sp = new ServiceCollection().AddCaching(new CachingOptions
            {
                Provider = CacheProvider.Redis,
                Redis = new RedisCacheSettings { ConnectionString = "127.0.0.1:1,abortConnect=false,connectTimeout=500,syncTimeout=500" }
            }).BuildServiceProvider();
            var cache = sp.GetRequiredService<ICacheService>();

            await cache.SetAsync("k", 1);
            Assert.Equal(0, await cache.GetAsync<int>("k"));
            Assert.False(await cache.ExistsAsync("k"));
        }

        [Fact]
        public void Redis_without_connection_string_fails_at_startup()
        {
            var ex = Assert.Throws<InvalidOperationException>(() =>
                new ServiceCollection().AddCaching(new CachingOptions { Provider = CacheProvider.Redis }));
            Assert.Contains("ConnectionString", ex.Message);
        }

        [Theory]
        [InlineData(null, typeof(MemoryCacheService))]
        [InlineData("InMemory", typeof(MemoryCacheService))]
        [InlineData("Redis", typeof(RedisCacheService))]
        public void Provider_is_read_from_configuration(string? configured, Type expected)
        {
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Caching:Provider"] = configured,
                ["Caching:Redis:ConnectionString"] = "localhost:6379,abortConnect=false"
            }).Build();

            using var sp = new ServiceCollection().AddCaching(configuration).BuildServiceProvider();
            Assert.IsType(expected, sp.GetRequiredService<ICacheService>());
        }
    }
}
