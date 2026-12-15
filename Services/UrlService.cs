using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using QuickRoute.Cache;
using QuickRoute.Data;
using QuickRoute.Models;

namespace QuickRoute.Services;

public class UrlService(AppDbContext db, UrlCache cache, ILogger<UrlService> logger)
{
    public async Task<ShortUrl> CreateAsync(string url, string? alias, int? hours)
    {
        var id = await db.Database.SqlQueryRaw<long>(
            """SELECT nextval(pg_get_serial_sequence('"ShortUrls"', 'Id')) AS "Value" """)
            .SingleAsync();
        var link = new ShortUrl
        {
            Id = id, ShortCode = Base62.Encode(id), OriginalUrl = url, Alias = alias,
            ExpiresAt = hours.HasValue ? DateTime.UtcNow.AddHours(hours.Value) : null
        };
        db.ShortUrls.Add(link);
        await db.SaveChangesAsync();
        logger.LogInformation("Created link {Code}", link.ShortCode);
        return link;
    }

    private IQueryable<ShortUrl> Find(string key, bool alias) =>
        db.ShortUrls.Where(link => alias ? link.Alias == key : link.ShortCode == key);

    public async Task<IResult> RedirectAsync(string key, bool alias, IHeaderDictionary? timing = null)
    {
        var start = timing is null ? 0 : Stopwatch.GetTimestamp();
        var link = await cache.ResolveAsync(alias ? "/" + key : "/r/" + key, () =>
            Find(key, alias).Select(x => new Destination(x.Id, x.OriginalUrl, x.ExpiresAt)).SingleOrDefaultAsync());
        if (link is null) return Results.NotFound();
        if (link.ExpiresAt <= DateTime.UtcNow) return Results.StatusCode(410);

        // One statement updates both counters or neither. statement_timestamp() is
        // stable across the statement, even for a request spanning UTC midnight.
        var writeStart = timing is null ? 0 : Stopwatch.GetTimestamp();
        var changes = await db.Database.ExecuteSqlInterpolatedAsync($"""
            WITH visited AS (
                UPDATE "ShortUrls"
                SET "HitCount" = "HitCount" + 1,
                    "LastAccessedAt" = GREATEST("LastAccessedAt", statement_timestamp())
                WHERE "Id" = {link.Id} AND ("ExpiresAt" IS NULL OR "ExpiresAt" > statement_timestamp())
                RETURNING "Id"
            )
            INSERT INTO "DailyClicks" ("LinkId", "Day", "Clicks")
            SELECT "Id", (statement_timestamp() AT TIME ZONE 'UTC')::date, 1 FROM visited
            ON CONFLICT ("LinkId", "Day") DO UPDATE SET "Clicks" = "DailyClicks"."Clicks" + 1
            """);
        if (changes == 0) return Results.StatusCode(410);
        if (timing is not null)
        {
            var write = Stopwatch.GetElapsedTime(writeStart).TotalMilliseconds;
            var lookup = Stopwatch.GetElapsedTime(start, writeStart).TotalMilliseconds;
            timing["Server-Timing"] = FormattableString.Invariant($"lookup;dur={lookup:F3}, analytics;dur={write:F3}");
        }
        cache.RecordRedirect();
        return Results.Redirect(link.Url);
    }

    public async Task<IResult> AnalyticsAsync(string key, bool alias)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var start = today.AddDays(-6);
        var result = await Find(key, alias).Select(x => new
        {
            x.ShortCode, x.Alias, x.CreatedAt, x.ExpiresAt, x.LastAccessedAt, x.HitCount,
            Days = db.DailyClicks.Where(d => d.LinkId == x.Id && d.Day >= start && d.Day <= today).ToList()
        }).SingleOrDefaultAsync();
        if (result is null) return Results.NotFound();

        var counts = result.Days.ToDictionary(d => d.Day, d => d.Clicks);
        return Results.Ok(new
        {
            result.ShortCode, result.Alias, result.CreatedAt, result.ExpiresAt,
            result.LastAccessedAt, result.HitCount, expired = result.ExpiresAt <= DateTime.UtcNow,
            daily = Enumerable.Range(0, 7).Select(i => start.AddDays(i))
                .Select(day => new { day, clicks = counts.GetValueOrDefault(day) })
        });
    }
}
