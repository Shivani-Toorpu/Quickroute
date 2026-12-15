using System.Text.RegularExpressions;
using System.Threading.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Npgsql;
using QuickRoute.Cache;
using QuickRoute.Data;
using QuickRoute.Services;

var builder = WebApplication.CreateBuilder(args);
var services = builder.Services;
var config = builder.Configuration;
var azureIngress = config.GetValue<bool>("QuickRoute:AzureIngress");

// Container hosts may assign a port at runtime. Keep explicit ASP.NET URLs authoritative.
if (config["urls"] is null && int.TryParse(config["PORT"], out var port) && port is > 0 and <= 65535)
    builder.WebHost.UseUrls($"http://0.0.0.0:{port}");

if (config["QuickRoute:BaseUrl"] is { } originSetting &&
    (!Uri.TryCreate(originSetting, UriKind.Absolute, out var publicUrl) ||
     publicUrl.Scheme is not ("http" or "https") || publicUrl.UserInfo.Length > 0 ||
     publicUrl.PathAndQuery != "/" || publicUrl.Fragment.Length > 0))
    throw new InvalidOperationException("QuickRoute:BaseUrl must be an HTTP or HTTPS origin without a path.");

if (builder.Environment.IsDevelopment())
{
    services.AddEndpointsApiExplorer();
    services.AddSwaggerGen();
}
services.AddProblemDetails();
services.AddDbContext<AppDbContext>((provider, options) =>
{
    var settings = provider.GetRequiredService<IConfiguration>();
    var connection = settings.GetConnectionString("DefaultConnection")
        ?? (settings["NEON_DATABASE_URL"] is { Length: > 0 } uri
            ? NeonConnection.FromUri(uri)
            : throw new InvalidOperationException("Set the database connection. See readme.md for setup."));
    options.UseNpgsql(connection);
});

services.AddKeyedSingleton<IMemoryCache>("links", (_, _) =>
    new MemoryCache(new MemoryCacheOptions
    {
        SizeLimit = config.GetValue("Cache:MaxEntries", 1000), TrackStatistics = true
    }));
services.AddSingleton<UrlCache>();
services.AddScoped<UrlService>();
services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = 429;
    foreach (var (name, limit) in new[] { ("Create", 10), ("Stats", 60), ("Redirect", 600) })
    {
        options.AddPolicy(name, context =>
        {
            var address = context.Connection.RemoteIpAddress?.ToString() ?? "local";
            // Azure Container Apps appends the observed client IP at the right edge.
            if (azureIngress && context.Request.Headers["X-Forwarded-For"].LastOrDefault() is { } chain &&
                System.Net.IPAddress.TryParse(chain[(chain.LastIndexOf(',') + 1)..].Trim(), out var client))
                address = client.ToString();
            var permits = config.GetValue($"RateLimits:{name}", limit);
            return permits == 0 ? RateLimitPartition.GetNoLimiter(address)
                : RateLimitPartition.GetFixedWindowLimiter(address, _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = permits, Window = TimeSpan.FromMinutes(1)
                });
        });
    }
});

var app = builder.Build();
app.UseExceptionHandler();
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}
await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await db.Database.MigrateAsync();
}

app.UseFileServer();
app.UseRouting();
app.UseRateLimiter();
app.MapGet("/health", async (AppDbContext db) => await db.Database.CanConnectAsync()
    ? Results.Ok() : Results.StatusCode(503));

app.MapPost("/api/shorten", (UrlRequest request, UrlService svc, HttpRequest http) =>
    Create(request, svc, http, false)).RequireRateLimiting("Create");
app.MapPost("/shorten", (UrlRequest request, UrlService svc, HttpRequest http) =>
    Create(request, svc, http, true)).RequireRateLimiting("Create").ExcludeFromDescription();
app.MapGet("/api/cache/stats", (UrlCache cache) => cache.Stats()).RequireRateLimiting("Stats");
app.MapGet("/stats", (UrlCache cache) => cache.Stats()).RequireRateLimiting("Stats").ExcludeFromDescription();
app.MapGet("/api/links/{code}/stats", (string code, bool? alias, UrlService svc) =>
    svc.AnalyticsAsync(code, alias == true)).RequireRateLimiting("Stats");

app.MapGet("/r/{code}", (string code, HttpResponse response, UrlService svc) =>
    Redirect(code, false, response, svc)).RequireRateLimiting("Redirect").Produces(302).Produces(404).Produces(410);
app.MapGet("/{alias}", (string alias, HttpResponse response, UrlService svc) =>
    Redirect(alias, true, response, svc)).RequireRateLimiting("Redirect").Produces(302).Produces(404).Produces(410);
app.Run();

Task<IResult> Redirect(string key, bool alias, HttpResponse response, UrlService svc)
{
    response.Headers.CacheControl = "no-store";
    if (key.Length > 30 || key.Contains('.')) return Task.FromResult(Results.NotFound());
    return svc.RedirectAsync(key, alias, app.Environment.IsEnvironment("Benchmark") ? response.Headers : null);
}

async Task<IResult> Create(UrlRequest request, UrlService svc, HttpRequest http, bool legacy)
{
    var origin = config["QuickRoute:BaseUrl"]?.TrimEnd('/') ?? $"{http.Scheme}://{http.Host}{http.PathBase}";
    if (request.Url is not { Length: > 0 and <= 4096 } || request.Url.Any(char.IsControl)
        || !Uri.TryCreate(request.Url, UriKind.Absolute, out var url)
        || url.Scheme is not ("http" or "https") || url.Host.Length == 0 || url.UserInfo.Length > 0
        || url.Authority.Equals(new Uri(origin).Authority, StringComparison.OrdinalIgnoreCase))
        return Results.Problem("Use an external HTTP or HTTPS address of up to 4,096 characters.", statusCode: 400);

    var alias = request.CustomAlias?.Trim().ToLowerInvariant();
    if (string.IsNullOrEmpty(alias)) alias = null;
    if (alias != null && (!Regex.IsMatch(alias, "^[a-z0-9-]{3,30}$")
        || alias is "api" or "stats" or "health" or "swagger" or "shorten" or "analytics"))
        return Results.Problem("Choose an available path with 3–30 letters, numbers or hyphens.", statusCode: 400);
    if (request.ExpiresInHours is < 1 or > 720)
        return Results.Problem("Choose between 1 and 720 hours.", statusCode: 400);
    try
    {
        var link = await svc.CreateAsync(url.AbsoluteUri, alias, request.ExpiresInHours);
        var shortUrl = $"{origin}/{alias ?? "r/" + link.ShortCode}";
        var data = new { link.ShortCode, shortUrl, customAlias = alias, link.CreatedAt, link.ExpiresAt, link.HitCount };
        return legacy ? Results.Ok(data) : Results.Created(shortUrl, data);
    }
    catch (DbUpdateException ex) when (ex.InnerException is PostgresException
        { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "IX_ShortUrls_Alias" })
    {
        return Results.Problem("This alias is already taken.", statusCode: 409);
    }
}

record UrlRequest(string Url, string? CustomAlias = null, int? ExpiresInHours = null);
public partial class Program { }
