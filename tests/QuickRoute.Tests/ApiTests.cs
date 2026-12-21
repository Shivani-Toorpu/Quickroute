using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Npgsql;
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

    private static WebApplicationFactory<Program> StartApi()
    {
        var connection = Environment.GetEnvironmentVariable("QUICKROUTE_TEST_DB")!;
        if (new NpgsqlConnectionStringBuilder(connection).Database != "quickroute_test")
            throw new InvalidOperationException("Integration tests require the quickroute_test database.");

        return new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.UseSetting("ConnectionStrings:DefaultConnection", connection);
        });
    }

    private record Link(string ShortCode, string ShortUrl);

    [PostgresFact]
    public async Task CreatedLinkRedirectsAndRecordsClicks()
    {
        await using var app = StartApi();
        using var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        const string url = "https://example.org/article";

        using var created = await client.PostAsJsonAsync("/api/shorten", new { url });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var link = (await created.Content.ReadFromJsonAsync<Link>())!;

        // Visit once with an empty cache and once with a cached destination.
        for (var visit = 0; visit < 2; visit++)
        {
            using var redirect = await client.GetAsync(link.ShortUrl);
            Assert.Equal(HttpStatusCode.Found, redirect.StatusCode);
            Assert.Equal(url, redirect.Headers.Location?.AbsoluteUri);
        }

        var stats = await client.GetFromJsonAsync<System.Text.Json.JsonElement>($"/api/links/{link.ShortCode}/stats");
        Assert.Equal(2, stats.GetProperty("hitCount").GetInt32());
    }

    [PostgresFact]
    public async Task DuplicateAliasIsRejected()
    {
        await using var app = StartApi();
        using var client = app.CreateClient();
        var request = new { url = "https://example.org/", customAlias = Guid.NewGuid().ToString("N")[..16] };

        using var first = await client.PostAsJsonAsync("/api/shorten", request);
        using var duplicate = await client.PostAsJsonAsync("/api/shorten", request);

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
    }

    [PostgresFact]
    public async Task InvalidDestinationIsRejected()
    {
        await using var app = StartApi();
        using var client = app.CreateClient();
        using var response = await client.PostAsJsonAsync("/api/shorten", new { url = "not a url" });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
