# Redirect benchmark · 15 December 2026

On a popular-link workload at 50 virtual users, caching increased throughput by 42.4% and reduced p95 latency by 38.2%. On the cyclic workload no lookup hit the cache. The access pattern matters as much as the configured capacity.

| Workload | Cache | VUs | Duration | Redirects | Requests/s | Mean ms | p95 ms | p99 ms | Destination reads | Hits |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Popular | Off | 50 | 30s | 51,267 | 1,709 | 26.13 | 58.74 | 142.83 | 51,267 | 0 |
| Popular | On | 50 | 30s | 73,045 | 2,434 | 17.74 | 36.32 | 86.54 | 7,443 | 65,602 |
| Uniform cycle | On | 50 | 30s | 45,601 | 1,520 | 29.47 | 60.90 | 131.35 | 45,601 | 0 |
| Popular | On | 100 | 300s | 978,443 | 3,261 | 26.88 | 60.03 | 144.46 | 98,020 | 880,423 |

All checks passed. Each check verified HTTP 302 and the exact Location header. Redirects were not followed. In the second row 65,602 / 73,045 = 89.81% of destination queries were avoided. Every successful redirect still issued one database statement updating both aggregate counts. Reads here mean destination queries, not disk operations.

A separate loopback check issued 100 concurrent POST requests with distinct destinations and the creation limit disabled. All 100 returned 201 with different codes. All 100 generated links returned 302 with their expected destinations.

The 1,000 requests/s throughput goal was met. The 20 ms p95 target was missed. The latency numbers cover the entire workload including misses and analytics writes. These are individual runs on a shared development machine, not a production capacity estimate. The five-minute run overlapped other development work including a Docker build. Memory use was not measured.

## Reproduce

Windows, .NET 10 Release, PostgreSQL 18, k6 1.6.1, all on the same machine over loopback HTTP. The cache starts empty for each run. PostgreSQL remains running between runs. The script uses 10,000 synthetic root paths. Nine in ten requests cycle over 100 popular links. The remainder visit the other 9,900. The uniform case cycles over all 10,000 before reusing a path, exceeding the 1,000-entry cache.

1. Create a new empty disposable database. Run the seed **before** starting the app. This exercises the migration from the earlier serial-ID table. For example, with local PostgreSQL:

```powershell
createdb -U postgres quickroute_bench
psql -U postgres -d quickroute_bench -v ON_ERROR_STOP=1 -f benchmarks/seed.sql
```

2. In a dedicated PowerShell window set the test connection, disable only the redirect budget and run the Release build. Change the password placeholder. Never disable public limits for benchmarking.

```powershell
$env:ConnectionStrings__DefaultConnection = 'Host=localhost;Database=quickroute_bench;Username=postgres;Password=YOUR_PASSWORD'
$env:Logging__LogLevel__Default = 'Warning'
$env:RateLimits__Redirect = '0'
$env:Cache__Enabled = 'false'
dotnet run --project QuickRoute.csproj --no-launch-profile -c Release -- --urls http://127.0.0.1:55181
```

3. In a second PowerShell window run one scenario at a time. Between scenarios stop the app with Ctrl+C, set `$env:Cache__Enabled = 'true'` in the server window and repeat the dotnet command. Collect /api/cache/stats after each scenario, before restarting.

```powershell
$env:BASE_URL = 'http://127.0.0.1:55181'
k6 run benchmarks/redirects.js
Invoke-RestMethod "$env:BASE_URL/api/cache/stats"
```

Repeat the default command with caching enabled, then use the following commands for the remaining two scenarios, restarting the app before each.

```powershell
k6 run -e UNIFORM=1 benchmarks/redirects.js
k6 run -e VUS=100 -e DURATION=300s benchmarks/redirects.js
```

The separate root loadtest.js is a smaller fixed-rate smoke test. It creates 500 records and needs both RateLimits__Create and RateLimits__Redirect set to zero on the isolated server. It was not used for the table above.

## Follow-up experiment — where did the time go?

Four additional 30-second runs used the popular workload, 50 virtual users, caching enabled and a fresh application process for each run. In a dedicated PowerShell window set `$env:ASPNETCORE_ENVIRONMENT = 'Benchmark'` before starting the server with the same setup above. This adds a Server-Timing header for k6. Leave the environment unset for normal runs.

| Run | Connection setting | Redirects | Lookup p95 | Analytics p95 | HTTP p95 |
|---|---|---:|---:|---:|---:|
| 1 | Default | 47,446 | 6.68 ms | 16.45 ms | 49.60 ms |
| 2 | Prepared | 52,177 | 6.45 ms | 14.25 ms | 43.97 ms |
| 3 | Prepared | 57,748 | 2.86 ms | 14.38 ms | 42.94 ms |
| 4 | Default | 41,872 | 8.99 ms | 18.68 ms | 55.62 ms |

For the prepared runs, append `;Max Auto Prepare=10;Auto Prepare Min Usages=3` to the original Npgsql connection string. The driver can prepare frequently repeated SQL statements and reuse them on each connection. Compose now uses this setting. Direct .NET runs still respect the supplied connection string.

All 199,243 checks verified the redirect status and destination. Analytics took longer than lookup at p95 in all four runs. These individual percentiles cannot be added or subtracted to assign the rest of the HTTP time to one cause. Client timing includes work outside the measured service methods. The final default run overlapped a local build. Treat these as exploratory comparisons within this session. Neither prepared run reached the 20 ms target.
