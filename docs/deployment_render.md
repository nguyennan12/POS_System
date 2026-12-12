# Deploy POS: Render API + existing PostgreSQL/Redis + Windows installer

## Architecture

- Backend: Render Docker Web Service, branch `develop`, initially one instance.
- PostgreSQL and Redis: use the existing provider endpoints. No Render datastore needs to be created.
- Desktop: WPF .NET 10, self-contained Windows x64 publish, packaged with Inno Setup.
- Downloads: a public GitHub Releases repository (can be separate from the private source repository).
- Landing page: Render Static Site if it produces static HTML/assets. Its download button points to the release asset.

## 1. Backend service settings

In Render, create a Web Service linked to this repository:

| Setting | Value |
| --- | --- |
| Branch | `develop` |
| Language / Runtime | Docker |
| Root Directory | Leave empty (repository root) |
| Dockerfile Path | `docker/production/Dockerfile` |
| Docker Build Context Directory | `.` |
| Docker Command | Leave empty (use the image entrypoint) |
| Health Check Path | `/health/db` |
| Instances | 1 (SignalR currently has no Redis backplane) |
| Region | Choose one close to the existing database and users |

Render injects `PORT`; the Docker entrypoint already binds `0.0.0.0:$PORT`.
Do not deploy Docker Compose on this Web Service; Compose's `postgres` and `redis` hostnames are local-container names.

Use a paid instance for actual store operation. Free Web Services can sleep after 15 idle minutes, delaying login, payment webhooks and realtime connections.

## 2. Render Environment

Enter these keys in the service's Environment page. These are ASP.NET Core configuration keys with **double underscores**, not the uppercase Compose aliases such as `JWT_SECRET`.

| Key | Value |
| --- | --- |
| `ASPNETCORE_ENVIRONMENT` | `Production` |
| `ConnectionStrings__Default` | Existing PostgreSQL connection string in Npgsql format (below) |
| `Redis__ConnectionString` | Existing Redis connection string in StackExchange.Redis format (below) |
| `Jwt__Secret` | Strong random secret, at least 32 bytes; preserve the existing secret when migrating |
| `Auth__PinLookupSecret` | Separate strong random secret; preserve the existing value for a populated database |
| `Jwt__Issuer` | `pos-api` |
| `Jwt__Audience` | `pos-clients` |
| `Hosting__HttpsRedirectionEnabled` | `false` (Render handles public HTTPS at its edge) |
| `Database__MigrateOnStartup` | `true` for the single-instance startup approach below |
| `Scanner__PublicBaseUrl` | `https://YOUR-API.onrender.com` (or your API custom domain) |
| `Groq__Enabled` | `false`, or `true` with the optional AI settings below |

Connection URLs are **not directly interchangeable** with the strings expected by this application.

PostgreSQL URL from the provider:

```text
postgresql://USER:PASSWORD@HOST:5432/DATABASE?sslmode=require
```

Set `ConnectionStrings__Default` to:

```text
Host=HOST;Port=5432;Database=DATABASE;Username=USER;Password=PASSWORD;SSL Mode=Require
```

Use the provider's required TLS verification mode and CA configuration; use `SSL Mode=VerifyFull` when supported/required. Decode percent-encoded username/password components from the URL before constructing the connection string. Quote values containing connection-string separators (for example semicolons in passwords). Do not disable certificate validation to work around a connection failure.

Redis URL:

```text
rediss://default:PASSWORD@HOST:PORT
```

Set `Redis__ConnectionString` to:

```text
HOST:PORT,user=default,password=PASSWORD,ssl=true,abortConnect=false
```

For `redis://`, use the TLS setting required by that provider (normally `ssl=false`). Omit `user` or `password` only if the provider doesn't require it; include `defaultDatabase=N` if the URL selects a database. Use the provider's native StackExchange.Redis connection string when available. An HTTP/REST Redis endpoint cannot be used here: the app needs a Redis TCP endpoint.

External databases must be reachable from Render, with the appropriate firewall/network access. A private-only endpoint from another hosting provider may need that provider's public endpoint or private connectivity.

Redis cache reads/writes have a one-second application wait budget. Connection,
timeout or Redis command errors are logged and treated as a cache miss/skipped
write for that request; authorization still queries PostgreSQL and enforces the
stored permissions. Cache invalidation errors remain visible to mutation handlers.
Configure the Redis application's ACL to permit its cache commands, including
`GET`, `SETEX` and `DEL`; persist ACL changes using the provider's supported method.

Store-layout graph queries use split queries for cells, zones, shelves, levels
and placements to avoid multiplying collection rows. After deploying a fix for
layout timeouts, reopen the layout screen; no SQL reseed or desktop reinstall is
required. PostgreSQL regression coverage can be run against a dedicated local
test database via `POS_TEST_POSTGRES` and the `StoreLayoutRepositoryTests` filter.

Optional AI:

```text
Groq__Enabled=true
Groq__ApiKey=YOUR_GROQ_KEY
Groq__Model=YOUR_SUPPORTED_GROQ_MODEL
```

Optional SePay:

```text
Payments__SePay__Enabled=true
Payments__SePay__Mode=Production
Payments__SePay__BankCode=YOUR_BANK_CODE
Payments__SePay__AccountNo=YOUR_ACCOUNT_NUMBER
Payments__SePay__AccountName=YOUR_ACCOUNT_NAME
Payments__SePay__ExpectedGateway=YOUR_GATEWAY
Payments__SePay__WebhookSecret=YOUR_WEBHOOK_SECRET
```

Configure SePay to POST to `https://YOUR-API.onrender.com/api/v1/payments/webhook/sepay` with the authentication expected by the application. Reconciliation additionally requires `Payments__SePay__ApiToken` and `Payments__SePay__ReconciliationEnabled=true`.

Desktop requests do not need browser CORS. If a browser application uses the payment hub, add its exact origin as `PaymentHub__AllowedOrigins__0=https://YOUR-WEB-DOMAIN` (no trailing slash/path). The download-only landing page does not need this.

Leave `Serilog__LokiUrl` unset unless you have a reachable Loki endpoint. Console logs are available in Render; the Compose-only `global_alloy` hostname will not resolve there. Keep all API/database credentials out of the desktop installer and landing page.

## 3. Migrations and existing data

Back up the existing database before first deployment.

Simple single-instance setup: set `Database__MigrateOnStartup=true`. In Production the API applies EF schema migrations before serving traffic, **without running development seeders**. A migration/startup error exits with a nonzero status so the deployment cannot silently appear successful.

For a paid Render service, the preferred separate migration step is:

```text
Pre-Deploy Command: dotnet POS.Api.dll --migrate-only
Database__MigrateOnStartup=false
```

This command is available inside the runtime image and doesn't require installing the .NET SDK or EF CLI there. Use one migration mechanism at a time.

An existing seeded POS database retains users, stores and permissions. For a completely empty database, schema migrations alone do not create an owner/store: provision production reference data and the initial owner separately. Do not switch the public API to Development to run demo seeders.

For EF tooling on a developer machine, explicitly configure the target (the design-time factory no longer silently targets localhost):

```powershell
$env:ConnectionStrings__Default = 'YOUR_NPGSQL_CONNECTION_STRING'
dotnet ef database update --project src/POS.Infrastructure --startup-project src/POS.Api
```

When preserving existing employee PINs, use the original `Auth__PinLookupSecret`. Replacing it makes the existing lookup hashes incompatible.

## 4. Verify the API

### SePay Dashboard test-send contract

`POST /api/v1/payments/webhook/sepay` accepts SePay's Dashboard sample with `id=0`
only after the usual HMAC-SHA256, timestamp and payload checks. A valid sample
returns HTTP 200 with `{"success":true}` and logs `SePay webhook test probe accepted`.
It does not persist a bank transaction, queue settlement or change any order.
Negative IDs and invalid signatures remain rejected with HTTP 400. Positive IDs
continue through normal transaction deduplication and settlement. A successful
Dashboard probe proves endpoint/authentication compatibility, not a completed sale.

After deployment:

```powershell
Invoke-WebRequest https://YOUR-API.onrender.com/health/db
```

Expect HTTP 200. This endpoint checks both PostgreSQL and Redis. Test login, a normal sale, payment realtime updates and phone scanner links from another network. Scalar/OpenAPI UI is intentionally disabled in Production.

`/health` currently also has a controller route; use `/health/db` for Render's health check to avoid that overlapping route.

## 5. Publish and package WPF on Windows

Install the .NET 10 SDK on the build machine. From the repository root:

```powershell
.\scripts\Publish-Desktop.ps1 -ApiBaseUrl 'https://YOUR-API.onrender.com/' -Version '1.0.0'
```

This creates `artifacts/desktop/win-x64`, includes the .NET runtime, writes the production API URL only into the published configuration and clears the sample Wi-Fi password in that distribution. It doesn't modify your source appsettings. Release builds exclude Development settings; SignalR uses the same API origin at `/hubs/payment`.

Test `artifacts/desktop/win-x64/POS.WinUI.exe`, then install Inno Setup and compile:

```powershell
& 'C:\Program Files (x86)\Inno Setup 6\ISCC.exe' /DAppVersion=1.0.0 .\packaging\POS.iss
```

Adjust the compiler path for your installed Inno Setup version. The output is `artifacts/installer/POS-Setup.exe`. Installation is per-user and does not require administrator privileges. Keep `AppId` unchanged across releases so installing a new version upgrades the same application. Sign installers with your Windows code-signing certificate when distributing publicly.

Upload `POS-Setup.exe` to a published GitHub Release, for example tag `v1.0.0`. Keep that asset name stable across releases. Public users need a public releases repository; a private source repository can stay private by publishing installers in a separate public repository.

This installer workflow uses manual upgrades; it does not implement an in-app automatic updater. Test install, launch, upgrade, printing and uninstall on a clean Windows x64 machine before distributing.

## 6. Landing page

The landing page source is not present in this checkout. For an existing static landing page, create a Render **Static Site** linked to its repository and use the appropriate settings:

| Landing implementation | Root Directory | Build Command | Publish Directory |
| --- | --- | --- | --- |
| Plain HTML/CSS/JS in `landing/` | `landing` | Leave empty | `.` |
| Vite app in `landing/` | `landing` | `npm ci && npm run build` (requires committed package-lock.json) | `dist` |

For a separate repository, use its actual root/folder. Next.js needs a static export to use Static Site; if it requires a server/SSR, use an appropriate Web Service instead.

Point the install button to the latest public release asset:

```html
<a href="https://github.com/OWNER/PUBLIC-RELEASES-REPO/releases/latest/download/POS-Setup.exe">
  Download POS for Windows x64
</a>
```

Use a normal link; the browser's `download` attribute is not reliable for cross-origin files. Show the version and Windows x64 requirement on the page. The installer is hosted as a release asset, so the landing page does not need to proxy large downloads through the API.

## References

- [Render Docker settings](https://render.com/docs/docker)
- [Render environment variables](https://render.com/docs/configure-environment-variables)
- [Render free service limits](https://render.com/docs/free)
- [Render Static Sites](https://render.com/docs/static-sites)
- [.NET publishing modes](https://learn.microsoft.com/en-us/dotnet/core/deploying/)
- [Inno Setup](https://jrsoftware.org/inno-setup)
- [GitHub latest-release download links](https://docs.github.com/en/repositories/releasing-projects-on-github/linking-to-releases)
