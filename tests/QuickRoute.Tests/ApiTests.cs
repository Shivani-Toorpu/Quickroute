using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using QuickRoute.Data;
using Xunit;

namespace QuickRoute.Tests;

public class ApiTests
{
    private sealed class PostgresFactAttribute : FactAttribute
    {
        public PostgresFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("QUICKROUTE_TEST_DB")))
                Skip = "Set QUICKROUTE_TEST_DB to run against a disposable quickroute_test database.";
        }
    }

    private static WebApplicationFactory<Program> StartApi(int createLimit = 100)
    {
        var connection = Environment.GetEnvironmentVariable("QUICKROUTE_TEST_DB")!;
        if (new NpgsqlConnectionStringBuilder(connection).Database != "quickroute_test")
            throw new InvalidOperationException("Integration tests require the quickroute_test database.");

        return new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:DefaultConnection", connection);
            builder.UseSetting("RateLimits:Create", createLimit.ToString());
        });
    }

    private record Link(string ShortCode, string ShortUrl);

    private static async Task<Link> CreateAsync(HttpClient client, string url)
    {
        using var response = await client.PostAsJsonAsync("/api/shorten", new { url });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<Link>())!;
    }

    [PostgresFact]
    public async Task ConcurrentCreationsHaveDistinctCodes()
    {
        await using var app = StartApi();
        using var client = app.CreateClient();
        var requests = Enumerable.Range(0, 40)
            .Select(i => CreateAsync(client, $"https://example.org/{i}"));
        var links = await Task.WhenAll(requests);
        Assert.All(links, link => Assert.NotEmpty(link.ShortCode));
        Assert.Equal(40, links.Select(link => link.ShortCode).Distinct().Count());
    }

    [PostgresFact]
    public async Task EveryRedirectCountsIncludingConcurrentCacheHits()
    {
        await using var app = StartApi();
        using var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        const string destination = "https://example.org/article";
        var link = await CreateAsync(client, destination);
        async Task Visit()
        {
            using var response = await client.GetAsync(link.ShortUrl);
            Assert.Equal(HttpStatusCode.Found, response.StatusCode);
            Assert.Equal(destination, response.Headers.Location?.AbsoluteUri);
        }

        await Visit();
        await Task.WhenAll(Enumerable.Range(0, 9).Select(_ => Visit()));

        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var record = await db.ShortUrls.SingleAsync(row => row.ShortCode == link.ShortCode);
        Assert.Equal(10, record.HitCount);
        var stats = await client.GetFromJsonAsync<System.Text.Json.JsonElement>($"/api/links/{link.ShortCode}/stats");
        Assert.Equal(7, stats.GetProperty("daily").GetArrayLength());
        Assert.Equal(10, stats.GetProperty("daily").EnumerateArray().Sum(day => day.GetProperty("clicks").GetInt32()));
        var cache = await client.GetFromJsonAsync<System.Text.Json.JsonElement>("/api/cache/stats");
        Assert.Equal(9, cache.GetProperty("cacheHits").GetInt32());
        Assert.Equal(1, cache.GetProperty("databaseReads").GetInt32());
    }

    [PostgresFact]
    public async Task InvalidDestinationIsRejected()
    {
        await using var app = StartApi();
        using var client = app.CreateClient();
        using var response = await client.PostAsJsonAsync("/shorten", new { url = "not a url" });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [PostgresFact]
    public async Task HostedLinksUseConfiguredOriginAndKeepTheDestinationPrivateInStats()
    {
        await using var parent = StartApi();
        await using var app = parent.WithWebHostBuilder(builder =>
            builder.UseSetting("QuickRoute:BaseUrl", "https://qr.example.org/"));
        using var client = app.CreateClient();
        const string destination = "https://example.org/private?ref=sample";
        var link = await CreateAsync(client, destination);
        Assert.Equal($"https://qr.example.org/r/{link.ShortCode}", link.ShortUrl);
        var stats = await client.GetStringAsync($"/api/links/{link.ShortCode}/stats");
        Assert.DoesNotContain(destination, stats);
        using var loop = await client.PostAsJsonAsync("/api/shorten", new { url = link.ShortUrl });
        Assert.Equal(HttpStatusCode.BadRequest, loop.StatusCode);
    }

    [PostgresFact]
    public async Task AliasIsUniqueAndExpiredLinksAreGoneEvenWhenCached()
    {
        await using var app = StartApi();
        using var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var alias = "demo-" + Guid.NewGuid().ToString("N")[..12];
        var request = new { url = "https://example.org/", customAlias = alias, expiresInHours = 1 };
        var results = await Task.WhenAll(client.PostAsJsonAsync("/api/shorten", request),
            client.PostAsJsonAsync("/api/shorten", request));
        Assert.Single(results, r => r.StatusCode == HttpStatusCode.Created);
        Assert.Single(results, r => r.StatusCode == HttpStatusCode.Conflict);
        Assert.Equal(HttpStatusCode.Found, (await client.GetAsync("/" + alias)).StatusCode);
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var past = DateTime.UtcNow.AddHours(-1);
        await db.ShortUrls.Where(x => x.Alias == alias).ExecuteUpdateAsync(s => s.SetProperty(x => x.ExpiresAt, past));
        Assert.Equal(HttpStatusCode.Gone, (await client.GetAsync("/" + alias)).StatusCode);
        Assert.Equal(1, (await db.ShortUrls.SingleAsync(x => x.Alias == alias)).HitCount);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/r/missing-code")).StatusCode);
    }

    [PostgresFact]
    public async Task OneRequestBudgetRejectsSecondCreation()
    {
        await using var app = StartApi(1);
        using var client = app.CreateClient();
        await CreateAsync(client, "https://example.org/");
        var response = await client.PostAsJsonAsync("/api/shorten", new { url = "https://example.org/" });
        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
    }
}
