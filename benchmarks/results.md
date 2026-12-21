# Local redirect benchmarks

With 50 virtual users, caching increased median throughput by **47.9%** and lowered median p95 latency by **29.0%** on the popular-link workload. Across 15 runs, all 658,384 requests returned HTTP 302 with the expected Location header. k6 did not follow redirects.

## Five runs per scenario

| Workload | Cache | Median requests/s | Median p95 | Median destination reads avoided |
|---|---|---:|---:|---:|
| Popular | Off | 1,285.95 | 62.29 ms | 0% |
| Popular | On | 1,902.45 | 44.23 ms | 89.80% |
| Uniform cycle | On | 1,268.66 | 63.95 ms | 0% |

Each trial lasted 30 seconds with 10,000 seeded aliases. Popular traffic sent 90% of requests to 100 aliases and the remainder to the other 9,900. The uniform cycle visited all 10,000 before repeating. That exceeded the 1,000-entry cache and produced zero hits. Each redirect still updated click analytics in PostgreSQL.

Throughput gain compares the two popular workloads using (cached rate / uncached rate − 1). Latency reduction uses (1 − cached p95 / uncached p95). Each input is the median of five unrounded k6 measurements. Destination reads avoided equal cache hits divided by redirects in each run.

The [original single comparison](https://github.com/Shivani-Toorpu/Quickroute/blob/2a97fff/benchmarks/results.md) measured 2,434 cached requests/s, 36.32 ms p95 and 89.81% reads avoided. Both comparisons exceeded 1,000 requests/s and missed the 20 ms p95 goal. Run conditions vary, so the difference cannot be attributed to code changes alone. These measurements describe local performance with the redirect rate limit disabled.

<details>
<summary>All 15 trials in execution order</summary>

| Round | Scenario | Redirects | Requests/s | p95 ms | Hits | Destination reads |
|---|---|---:|---:|---:|---:|---:|
| 1 | Popular off | 38770 | 1290.78 | 62.73 | 0 | 38770 |
| 1 | Popular on | 50154 | 1671.01 | 47.48 | 45031 | 5123 |
| 1 | Uniform on | 35827 | 1193.85 | 67.85 | 0 | 35827 |
| 2 | Popular on | 57102 | 1902.45 | 44.05 | 51285 | 5817 |
| 2 | Popular off | 38787 | 1291.72 | 62.02 | 0 | 38787 |
| 2 | Uniform on | 39928 | 1329.84 | 62.51 | 0 | 39928 |
| 3 | Popular off | 37421 | 1246.35 | 62.29 | 0 | 37421 |
| 3 | Popular on | 58037 | 1933.32 | 44.23 | 52119 | 5918 |
| 3 | Uniform on | 41586 | 1385.64 | 63.95 | 0 | 41586 |
| 4 | Popular on | 51585 | 1717.89 | 46.38 | 46317 | 5268 |
| 4 | Popular off | 38615 | 1285.95 | 61.28 | 0 | 38615 |
| 4 | Uniform on | 38082 | 1268.66 | 63.62 | 0 | 38082 |
| 5 | Popular off | 37260 | 1240.85 | 63.04 | 0 | 37260 |
| 5 | Popular on | 58526 | 1950.27 | 42.85 | 52567 | 5959 |
| 5 | Uniform on | 36704 | 1222.10 | 67.46 | 0 | 36704 |

</details>

## Reproduce locally

Use .NET 10 Release, PostgreSQL 18 and k6 1.6.1 on one Windows machine. Keep load tests on loopback. Use an empty disposable database and a dedicated PowerShell session. The seed creates the original table so startup migrations populate the alias paths used by k6.

```powershell
createdb -U postgres quickroute_bench
psql -U postgres -d quickroute_bench -v ON_ERROR_STOP=1 -f benchmarks/seed.sql
dotnet build QuickRoute.csproj -c Release
$env:ConnectionStrings__DefaultConnection = 'Host=127.0.0.1;Database=quickroute_bench;Username=postgres;Password=YOUR_PASSWORD'
$env:Logging__LogLevel__Default = 'Warning'
$env:RateLimits__Redirect = '0'
$env:Cache__Enabled = 'false'
dotnet bin/Release/net10.0/QuickRoute.dll --urls http://127.0.0.1:55181
```

In another PowerShell window, run one trial and collect its counters.

```powershell
$env:BASE_URL = 'http://127.0.0.1:55181'
Invoke-WebRequest "$env:BASE_URL/health" -UseBasicParsing
k6 run -e UNIFORM=0 benchmarks/redirects.js
Invoke-RestMethod "$env:BASE_URL/api/cache/stats"
```

Stop the app with Ctrl+C after every trial. Keep PostgreSQL running. Set `$env:Cache__Enabled` to `'true'` or `'false'` and repeat the `dotnet bin/Release/...` command. Use `UNIFORM=1` for the uniform trial with caching enabled.

Run five rounds. Start odd rounds with caching off and even rounds with caching on. Run the other popular-link trial next, then the uniform trial. Each app restart resets the cache and counters. Close the test shells afterwards to discard the local rate limit override.
