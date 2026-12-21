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

## Before sharing the demo

- Use a dedicated database. Back up existing data before applying migrations. Reverting code does not roll back database changes.
- Visit the link twice and check both clicks in Analytics. Link statistics are public.
- Keep rate limits enabled and run k6 locally. Visitors behind a proxy may share an IP budget.
- Confirm Swagger UI is disabled in production. Restrict public link creation if you cannot monitor abuse.

GitHub Actions builds and tests each push. Render builds the Docker image from the repository. The local Compose setup uses a separate database.
