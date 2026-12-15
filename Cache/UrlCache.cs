using Microsoft.Extensions.Caching.Memory;

namespace QuickRoute.Cache;

public record Destination(long Id, string Url, DateTime? ExpiresAt);

public class UrlCache([FromKeyedServices("links")] IMemoryCache memory, IConfiguration config)
{
    private readonly bool enabled = config.GetValue("Cache:Enabled", true);
    private readonly TimeSpan sliding = TimeSpan.FromMinutes(config.GetValue("Cache:SlidingMinutes", 10));
    private readonly TimeSpan lifetime = TimeSpan.FromMinutes(config.GetValue("Cache:AbsoluteMinutes", 60));
    private long reads;
    private long redirects;

    public async Task<Destination?> ResolveAsync(string key, Func<Task<Destination?>> load)
    {
        if (enabled && memory.TryGetValue<Destination>(key, out var cached))
            return cached;

        Interlocked.Increment(ref reads);
        var link = await load();
        if (!enabled || link is null) return link;

        var now = DateTime.UtcNow;
        var deadline = now + lifetime;
        if (link.ExpiresAt is DateTime expiry && expiry < deadline) deadline = expiry;
        if (deadline > now)
            memory.Set(key, link, new MemoryCacheEntryOptions
            {
                Size = 1, SlidingExpiration = sliding, AbsoluteExpiration = deadline
            });
        return link;
    }

    public void RecordRedirect() => Interlocked.Increment(ref redirects);

    public object Stats()
    {
        var stats = memory.GetCurrentStatistics()!;
        var total = stats.TotalHits + stats.TotalMisses;
        return new
        {
            enabled, cacheHits = stats.TotalHits, cacheMisses = stats.TotalMisses,
            cachedLinks = stats.CurrentEntryCount, databaseReads = Interlocked.Read(ref reads),
            redirects = Interlocked.Read(ref redirects),
            hitRatePercent = total == 0 ? 0 : Math.Round(100d * stats.TotalHits / total, 2)
        };
    }
}
