using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using QuickRoute.Cache;
using Xunit;

namespace QuickRoute.Tests;

public class UrlCacheTests
{
    private static readonly Destination Link = new(1, "https://example.org/", null);

    [Fact]
    public async Task CacheMissLoadsAndStoresDestination()
    {
        using var memory = new MemoryCache(new MemoryCacheOptions());
        var cache = new UrlCache(memory, new ConfigurationManager());

        var result = await cache.ResolveAsync("a", () => Task.FromResult<Destination?>(Link));

        Assert.Equal(Link, result);
        Assert.Equal(Link, memory.Get<Destination>("a"));
    }

    [Fact]
    public async Task CacheHitSkipsDatabaseLookup()
    {
        using var memory = new MemoryCache(new MemoryCacheOptions());
        var cache = new UrlCache(memory, new ConfigurationManager());
        memory.Set("a", Link);

        var result = await cache.ResolveAsync("a", () => throw new InvalidOperationException("Unexpected lookup"));

        Assert.Equal(Link, result);
    }

    [Fact]
    public async Task ExpiredLinkIsNotCached()
    {
        using var memory = new MemoryCache(new MemoryCacheOptions());
        var cache = new UrlCache(memory, new ConfigurationManager());
        var expired = Link with { ExpiresAt = DateTime.UtcNow.AddMinutes(-1) };

        await cache.ResolveAsync("a", () => Task.FromResult<Destination?>(expired));

        Assert.False(memory.TryGetValue("a", out _));
    }
}
