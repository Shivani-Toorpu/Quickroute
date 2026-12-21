# QuickRoute

[![Build and test](https://github.com/Shivani-Toorpu/Quickroute/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/Shivani-Toorpu/Quickroute/actions/workflows/ci.yml)

**[Try the live demo](https://quickroute-gj15.onrender.com/)** · Render may take about a minute to wake up after inactivity.

A URL shortener with custom aliases, expiring links and seven-day click charts. The system dashboard shows how much database work an in-process cache saves. Built with .NET 10 Minimal APIs, EF Core, PostgreSQL 18 and vanilla JavaScript.

To see the cache in action, shorten `https://example.com/`, open the short link twice, then check the analytics dashboard. Use public URLs only. Anyone with the short link can view its click counts.

[Guided exercises](docs/learning.md) · [Benchmark results and methodology](benchmarks/results.md) · [Tests](tests/QuickRoute.Tests) · [Deployment](docs/deployment.md)

In local k6 tests with 50 virtual users and 10,000 seeded links, caching avoided 89.8% of destination reads and increased median throughput from 1,286 to 1,902 redirects/s on a popular-link workload. Cycling evenly across all links produced zero hits. See the [five-run comparison](benchmarks/results.md) for the methodology and limitations.

## Start with Docker Desktop

Run these PowerShell commands from the repository root. The first line creates a local password file only if it does not already exist. If you copied .env.example manually, fill in the password before continuing.

```powershell
if (!(Test-Path .env)) { "POSTGRES_PASSWORD=$([guid]::NewGuid().ToString('N'))" | Set-Content .env -Encoding ascii }
docker compose up --build -d
docker compose logs -f web
```

Open [QuickRoute](http://localhost:5111) after the server starts. Ctrl+C stops following logs. Run `docker compose down` to stop the project. The database volume persists, so keep the same password. Set WEB_PORT in .env to choose a different local port. PostgreSQL is only exposed to the Compose network.

## Run directly with .NET 10 and PostgreSQL

Use a dedicated empty database or back up your existing QuickRoute database first. Replace the placeholder credentials. Skip the first command if you already have User Secrets configured.

```powershell
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Host=localhost;Database=quickroute;Username=YOUR_USER;Password=YOUR_PASSWORD" --project QuickRoute.csproj
dotnet run --project QuickRoute.csproj --launch-profile http
```

Development enables [Swagger UI](http://localhost:5111/swagger). In other environments supply `ConnectionStrings__DefaultConnection` or `NEON_DATABASE_URL` and set `QuickRoute__BaseUrl` to your trusted public origin. The fallback uses the request host for local development.

EF migrations run at startup. The baseline adopts the former ShortUrls table and treats old timezone-free creation times as UTC. The next migration widens counters and IDs, preserves old codes as root paths and adds daily counts. Historic totals remain intact. The chart starts collecting data after migration. Do not roll the baseline back against real data.

## API

| Request | Response |
|---|---|
| POST /api/shorten | 201 with shortCode, shortUrl, customAlias, createdAt, expiresAt and hitCount |
| GET /r/{code} | 302 to the destination, 404 if missing, 410 if expired |
| GET /{alias} | Same behavior for custom aliases and existing root links |
| GET /api/links/{code}/stats | Public lifetime count, dates and seven UTC days including today |
| GET /api/links/{alias}/stats?alias=true | Look up analytics by root path |
| GET /api/cache/stats | Process-level reads, hits, misses, entries and redirects |
| GET /health | 200 when PostgreSQL is reachable, 503 otherwise |

```json
{"url":"https://example.org/article","customAlias":"my-article","expiresInHours":24}
```

Both optional fields may be omitted. New aliases use 3–30 letters, numbers or hyphens and are stored lowercase. Expiration supports 1–720 hours. Duplicate aliases return 409, invalid inputs return 400. Every submission gets a new code. Use the returned shortUrl for new links.

## Tests and limits

```powershell
dotnet test QuickRoute.sln
```

Five unit tests cover the Base62 boundary, cache hits, misses and expired destinations. Three API tests cover creation and redirection with click tracking, duplicate aliases and invalid URLs.

Database tests skip unless QUICKROUTE_TEST_DB is set. They write rows to a disposable database named quickroute_test. The GitHub workflow provides PostgreSQL for each push. To run them locally with your own test instance:

```powershell
$env:QUICKROUTE_TEST_DB = "Host=localhost;Database=quickroute_test;Username=YOUR_USER;Password=YOUR_PASSWORD"
dotnet test QuickRoute.sln -c Release
```

[Configuration](appsettings.json) controls cache capacity, sliding and absolute lifetimes and per-IP request budgets per minute. Zero disables a rate policy for isolated benchmarks. Over-budget requests return 429. A proxy can make clients share an address. Configure trusted proxy handling before hosting behind one.

Codes and aggregate analytics are public. Clicks count redirect requests, including bots. A hit avoids one destination lookup while the atomic analytics update still requires PostgreSQL. Cache statistics reset when the application restarts. This single-instance demo has no account management or abuse moderation. Keep public creation restricted until those operational risks are addressed.
