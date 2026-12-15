using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using QuickRoute.Cache;
using Xunit;

namespace QuickRoute.Tests;

public class UrlCacheTests
{
    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 2)]
    public async Task CacheSwitchControlsDestinationReads(bool enabled, int expected)
    {
        using var memory = new MemoryCache(new MemoryCacheOptions { TrackStatistics = true });
        var settings = new ConfigurationManager { ["Cache:Enabled"] = enabled.ToString() };
        var cache = new UrlCache(memory, settings);
        var reads = 0;
        Task<Destination?> Load()
        {
            reads++;
            return Task.FromResult<Destination?>(new(1, "https://example.org/", null));
        }

        var first = await cache.ResolveAsync("a", Load);
        var second = await cache.ResolveAsync("a", Load);
        Assert.Equal("https://example.org/", first?.Url);
        Assert.Equal(first, second);
        Assert.Equal(expected, reads);
    }

    [Fact]
    public async Task MissingAndExpiredLinksAreNotStored()
    {
        using var memory = new MemoryCache(new MemoryCacheOptions { TrackStatistics = true });
        var cache = new UrlCache(memory, new ConfigurationManager());
        Assert.Null(await cache.ResolveAsync("a", () => Task.FromResult<Destination?>(null)));
        await cache.ResolveAsync("b", () => Task.FromResult<Destination?>(new(1, "https://example.org/", DateTime.UtcNow.AddMinutes(-1))));
        Assert.Equal(0, memory.Count);
    }
}
