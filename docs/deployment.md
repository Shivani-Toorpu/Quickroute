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

## Alternative deployment on Azure Container Apps and Neon

The GitHub workflow publishes a Linux image after tests pass on main. The [Azure template](../deploy/azure.json) creates a Consumption environment and a single public HTTPS web app. It uses 0.25 CPU, 0.5 GiB RAM, zero to one replicas and no persistent Azure log storage. It creates no paid container registry. These settings limit resource use but cannot enforce a spending cap. The first visit after idle time may take longer.

### First deployment

1. Use a new project on [Neon Free](https://console.neon.tech/). Choose PostgreSQL 18 if offered and a location near the Azure region. Keep the local and hosted databases separate. In **Connect**, turn connection pooling off and select the direct PostgreSQL URI. Use the default database owner for the new project so startup migrations can create tables.
2. Check that [GitHub Actions](https://github.com/Shivani-Toorpu/Quickroute/actions) finished both jobs. For anonymous Azure pulls the [container package](https://github.com/users/Shivani-Toorpu/packages/container/quickroute) must be public. The owner can use **Package settings → Change visibility** if it is private. This publishes the application image. No database credentials or local database contents belong in it.
3. Sign in to [Azure](https://portal.azure.com/). Check the subscription and spending limits. If Microsoft.App is unregistered, open **Subscriptions → your subscription → Resource providers**, search for Microsoft.App and select **Register**.
4. Open [Deploy to Azure](https://portal.azure.com/#create/Microsoft.Template/uri/https%3A%2F%2Fraw.githubusercontent.com%2FShivani-Toorpu%2FQuickroute%2Fmain%2Fdeploy%2Fazure.json). Create a dedicated resource group named `quickroute-demo` in a region supporting Container Apps. The template uses the resource group's location. Paste the Neon URI directly into **Neon Database Url**, a secure parameter. Never put it in Git, chat or a screenshot. Azure injects it at runtime using a secret reference.
5. Review the two planned resources and the subscription before selecting **Create**. This makes the demo publicly accessible. Use the deployment's **Outputs → quickRouteUrl** value. Test the homepage, `/health`, a new short link and both analytics views. No local demo data is transferred.

The template trusts only the last client address appended by Azure Container Apps ingress. Keep that switch off for other hosts. Use the direct URL ending in a Neon host under `.neon.tech` with the username and password included. The app enforces TLS certificate validation and channel binding. The original Npgsql connection setting, if supplied, takes priority.

### Costs and updates

Review [Azure's monthly Consumption allowance](https://azure.microsoft.com/en-us/pricing/details/container-apps/) and [Neon's current limits](https://neon.com/pricing). Use a subscription budget alert and monitor consumption. Alerts do not stop charges. Do not send k6 traffic to the hosted demo. Keep regular health polling off the database-backed endpoint so the database can sleep.

Each successful push publishes both a main tag and a commit tag. For predictable upgrades, create an Azure revision with the desired commit tag and verify health before switching traffic. A new push alone does not create an Azure revision. To retire the demo, confirm the dedicated group contains only this demo before deleting it. The Neon database is managed separately.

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
