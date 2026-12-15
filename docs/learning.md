# QuickRoute lab 1 — Follow one link

Start with [the cache tests](../tests/QuickRoute.Tests/UrlCacheTests.cs). Predict how many times the loader will run if you request the same code twice.

## 1. Run a unit test

A unit test checks a small piece of code with controlled inputs. The following command selects the cache tests by class name. It requires no running server or database.

```powershell
dotnet test QuickRoute.sln --filter FullyQualifiedName~UrlCacheTests
```

xUnit discovers methods marked with `[Fact]`. Read the first test in three parts.

1. **Arrange** creates an empty cache and a small function called `Load`. It returns a known URL and increments a counter each time it runs.
2. **Act** requests the same code twice.
3. **Assert** checks that both results match, the loader ran once with caching enabled and twice when disabled. A failed assertion makes the test fail.

In [Base62Tests](../tests/QuickRoute.Tests/Base62Tests.cs), `[Theory]` uses the same test logic with several input rows. Each `[InlineData]` row counts as one test. The boundary between 61 and 62 matters because the alphabet runs out of single digits there.

## 2. Follow the cache call

In [UrlCache](../Cache/UrlCache.cs), the first lookup misses. The cache calls the supplied loader and stores the destination. The second lookup returns it immediately. This is called cache-aside. The application decides when to read and populate the cache.

The real loader in [UrlService](../Services/UrlService.cs) asks PostgreSQL for the destination. The test substitutes a function that counts calls. Two simultaneous requests for an uncached code may both miss before either has populated the cache.

In [Program.cs](../Program.cs), singleton means the cache is shared across requests in one running application. Scoped means each request gets its own URL service and database context. The name `links` selects a dedicated cache so framework entries do not affect its limit or statistics.

**Experiment** — After [local setup](../readme.md), run these PowerShell commands. The first creates a new link. The two curl requests print the response headers without following the redirect.

```powershell
$base = 'http://localhost:5111'
$link = Invoke-RestMethod "$base/api/shorten" -Method Post -ContentType application/json -Body '{"url":"https://example.org/lesson"}'
Invoke-RestMethod "$base/api/cache/stats"
curl.exe -s -D - -o NUL $link.shortUrl
curl.exe -s -D - -o NUL $link.shortUrl
Invoke-RestMethod "$base/api/cache/stats"
```

With no other traffic, expect one additional miss and one additional hit. Restart the app and repeat the last two commands. The link still works because PostgreSQL retained it. Memory starts empty again.

## 3. Check what happens under concurrency

Two requests used to insert an empty code while waiting for their IDs. PostgreSQL rejected the second empty value because codes must be unique. A sequence is a database counter that reserves a different number for each request. QuickRoute now reserves the ID, encodes it and inserts a complete row. Gaps between IDs are harmless.

Two requests can also read the same click count, say 5, and both save 6. The database now performs `HitCount = HitCount + 1` directly. Both increments take effect and the count reaches 7. This update runs even on a cache hit. If PostgreSQL is unavailable, a cached destination alone cannot complete the redirect.

## 4. Run integration tests

Follow the [test database instructions](../readme.md#tests-and-limits). Then select the tests in [ApiTests](../tests/QuickRoute.Tests/ApiTests.cs).

```powershell
dotnet test QuickRoute.sln --filter FullyQualifiedName~ApiTests
```

`WebApplicationFactory` hosts the application inside the test process. Its HTTP client sends requests through routing, validation and the service into a real PostgreSQL database. Disabling automatic redirects lets the test inspect the 302 status and Location header. The click test then reads the stored count through a fresh database context.

The creation test starts 40 requests before awaiting them together with `Task.WhenAll`. This checks for failures and duplicate codes. It does not measure how many requests per second the server can sustain.

## 5. Read the GitHub Actions workflow

Open [ci.yml](../.github/workflows/ci.yml). YAML uses indentation to group settings. The push event starts a job on a temporary Linux machine called a runner. Its PostgreSQL service runs in a container, an isolated process with its own database files. The test password is only for this disposable service.

The steps check out the code and install the SDK. Restore downloads packages, build compiles the solution and test runs the compiled tests. The flags skip work already completed by the preceding step. After a push, open GitHub's Actions tab and expand the test step. Verify that all database tests ran. A skipped test gives no evidence about database behavior.

## 6. Try the rate limiter

A fixed window gives each client IP a budget for one minute. The first request starts the window. When the budget is used, further requests get HTTP 429 until a new window opens. Unlike a sliding window, this can allow two bursts close to the boundary.

Run the automated one-request experiment without changing your normal settings. Configure the disposable test database first.

```powershell
dotnet test QuickRoute.sln --filter FullyQualifiedName~OneRequestBudget
```

The test overrides the creation budget for its own application. The first creation gets 201. The second gets 429. The database never sees that second insert. Each named policy has a separate budget, so reading statistics still works.

## 7. Trace a seven-day chart

Create an alias and open it twice. Under Analytics, enter the alias path including the leading slash. Today's bar should show two clicks. The lifetime counter and daily counter are updated in a single SQL statement. PostgreSQL's ON CONFLICT inserts today's row on the first click and increments it thereafter. The API fills days with no clicks with zero. A day begins at midnight UTC.

The cache only stores destinations until the earlier of link expiration or cache expiration. The database checks expiration again during the counter update. This prevents an old cache entry from counting a visit after the link expires.

## 8. Understand Docker by running QuickRoute

An image packages application files and runtime dependencies. A container is a running instance of that image. Read the [Dockerfile](../Dockerfile) in two parts. The SDK builds the app. The runtime image receives the published output and starts it as a non-root user.

[Compose](../compose.yaml) creates a private network. Inside the web container, the hostname db reaches PostgreSQL. Port 5111 on your machine forwards to port 8080 inside the web container. A named volume keeps PostgreSQL files outside the lifetime of either container.

After the README setup, try these commands in order.

```powershell
docker compose ps
docker compose logs --tail 20 web
docker compose restart web
```

The first shows running services. The second shows the last 20 web log lines. The third restarts only the app. Reopen a previously created link. Its database record survives and the first destination lookup misses the freshly cleared cache.

## 9. Read a load test

In the [benchmark](../benchmarks/redirects.js), each virtual user repeatedly requests a link and verifies the Location header. k6 stops at the 302, keeping traffic on your computer. With a fixed number of users, faster responses allow more requests during the same 30 seconds. Compare reads per redirect rather than raw read totals. A p95 of 36 ms means 95% of measured requests completed within about 36 ms.
