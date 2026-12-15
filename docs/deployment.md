# Hosting a QuickRoute demo

## Render and Neon

The [live QuickRoute demo](https://quickroute-gj15.onrender.com/) runs as a Docker web service on Render. Neon stores the links and click counts in PostgreSQL. When Render puts the service to sleep, the in-memory cache and its counters reset. The first request can take about a minute.

To deploy your own copy, connect the repository to a Render web service and select Docker with the repository root as the build context. Set these environment variables in Render.

| Variable | Value |
|---|---|
| `ASPNETCORE_ENVIRONMENT` | `Production` |
| `NEON_DATABASE_URL` | The direct PostgreSQL URI from Neon with connection pooling disabled. Keep this secret. |
| `QuickRoute__BaseUrl` | Your service's public HTTPS origin, without a path |

Deploy the service. QuickRoute applies database migrations on startup. Check that `/health` returns HTTP 200, then create a link and verify that the generated URL uses your HTTPS host.

## Other container hosts

The default Compose setup is for local use. It uses a loopback address and keeps PostgreSQL off the public network. To run on a container host, build the repository's Dockerfile and connect it to a dedicated PostgreSQL database. One running web instance keeps the cache and rate counters consistent across visitors.

## Before connecting a domain

1. Back up any existing database. Test the migration on a copy. Startup applies EF Core migrations, so the database role must be able to create and alter this application's tables.
2. Supply `ConnectionStrings__DefaultConnection` in the host's secret store as an Npgsql connection string. Use the database provider's required TLS settings. A database URI alone is not the same format. Never commit a password or copy the local Compose password into a hosted service.
3. Set `QuickRoute__BaseUrl` to the exact external origin, for example `https://links.example.org`. Set `ASPNETCORE_ENVIRONMENT` to `Production`. The host should terminate HTTPS. Use its assigned `PORT` or send traffic to container port 8080. An explicit `ASPNETCORE_URLS` takes precedence.
4. Configure the host to check `GET /health`. A 200 indicates the app can reach PostgreSQL. Check startup logs for migration or connection errors before exposing the service.

## Verify with restricted access

- Create a short link to a harmless test destination. Confirm the returned URL uses the public HTTPS origin. Visit it twice and verify two clicks.
- Confirm that `/swagger/index.html` is unavailable. Leave the rate limits enabled. Benchmark mode and its timing headers are intended for isolated local tests.
- An upstream proxy can cause visitors to share one IP budget. Only accept forwarded client addresses from known proxies. Use the host's access controls to restrict demo creation until abuse reporting and link takedown are available. Link statistics are public to anyone who knows a path.
- Before a rollback, check database compatibility. Reverting a Git commit does not roll back a migration. The baseline cannot safely drop tables adopted from an earlier release.

GitHub Actions builds and tests the code and publishes the container on main. It does not provision a database, pay for hosting or publish a website. Any external auto-deployment integration must be checked independently.
