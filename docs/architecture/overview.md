# Gouws.HideMyEmail — Architecture Overview

A self-hosted "Hide My Email" admin panel: create throwaway forwarding aliases on your own domains,
and have them configured automatically on an external email-routing service (initially Cloudflare
Email Routing).

## Layout

```
src/
  Gouws.HideMyEmail.slnx
  Gouws.HideMyEmail.Web/            ASP.NET Core (net10.0) API + SPA host
    ClientApp/                      React 19 + TypeScript + MUI 7, webpack, Jest
    Controllers/  Dtos/  Entities/  Data/  Services/
    EmailRouting/                   provider abstraction
      Cloudflare/                   Cloudflare Email Routing provider
      Fake/                         in-memory provider for local dev / demos
  Gouws.HideMyEmail.Web.Tests/      xUnit (unit + WebApplicationFactory integration)
```

The ClientApp lives inside the Web project, with a `.slnx` and a sibling tests project. Everything
builds from public NuGet/npm packages only.

## Source of truth

- The **provider** (Cloudflare) is authoritative for whether mail actually routes.
- The **local SQLite DB** is authoritative for metadata the provider can't hold (label, note,
  source, timestamps) and is the index the UI reads.
- Every mutating operation calls the provider **first**, then persists locally. If the local write
  fails after a successful provider create, the service makes a best-effort compensating delete at
  the provider and surfaces the error.
- **Sync** (import) pulls the provider's rules and upserts them locally, keyed on
  `(Provider, ProviderRuleId)`. Local aliases whose rule no longer exists at the provider are
  flagged `IsMissingAtProvider = true`; they are never auto-deleted.

## Provider abstraction

```csharp
public interface IEmailRoutingProvider
{
	string Key { get; }                                   // "Cloudflare", "Fake"
	Task<IReadOnlyList<RoutingDomain>> GetDomainsAsync(CancellationToken ct);
	Task<IReadOnlyList<RoutingDestination>> GetDestinationsAsync(CancellationToken ct);
	Task<IReadOnlyList<RoutingRule>> ListRulesAsync(string domain, CancellationToken ct);
	Task<RoutingRule> CreateRuleAsync(CreateRoutingRule request, CancellationToken ct);
	Task<RoutingRule> UpdateRuleAsync(string domain, string ruleId, UpdateRoutingRule request,
		CancellationToken ct);
	Task DeleteRuleAsync(string domain, string ruleId, CancellationToken ct);  // 404 = success
}
```

- `IEmailRoutingProviderRegistry` resolves a provider by key and lists the enabled ones.
- Providers are registered with `services.AddEmailRoutingProvider<TProvider, TOptions>(sectionName)`
  and only become active when their config section has `Enabled: true`.
- Provider failures throw `EmailRoutingProviderException` (carries provider key, HTTP status,
  provider error messages). The API maps it to `502` ProblemDetails.
- Adding a new service = one class implementing `IEmailRoutingProvider` + one options class + one
  registration line. Nothing in services/controllers/UI changes.

### Cloudflare mapping

API base `https://api.cloudflare.com/client/v4`, `Authorization: Bearer <ApiToken>`.
Token needs *Zone → Email Routing Rules: Edit*, *Zone → Zone: Read*, and
*Account → Email Routing Addresses: Read* (only needed when `Destinations[]` isn't configured).

| Operation      | Cloudflare call |
|----------------|-----------------|
| Domains        | configured `Zones[]` (`ZoneId` + `Domain`) |
| Destinations   | configured `Destinations[]` if non-empty (treated as verified, no API call — the token then doesn't need *Email Routing Addresses*); otherwise `GET /accounts/{accountId}/email/routing/addresses` (paged) — `verified` non-null ⇒ verified |
| List rules     | `GET /zones/{zoneId}/email/routing/rules?page&per_page` (paged until `result_info` exhausted) |
| Create         | `POST /zones/{zoneId}/email/routing/rules` |
| Update         | `PUT /zones/{zoneId}/email/routing/rules/{ruleId}` (full rule body) |
| Delete         | `DELETE /zones/{zoneId}/email/routing/rules/{ruleId}` |

Rule body: `{ "name", "enabled", "matchers":[{"type":"literal","field":"to","value":<alias>}],
"actions":[{"type":"forward","value":[<destination>]}] }`.
Import only accepts rules with exactly one `literal`/`to` matcher and a `forward` action; catch-all,
`worker` and `drop` rules are counted as skipped.

## Configuration (`appsettings.json`)

```json
{
  "ConnectionStrings": { "HideMyEmail": "Data Source=hidemyemail.db" },
  "Backup": { "Directory": "backups", "BackupEnabled": true,
              "BackupIntervalSeconds": 86400, "BackupRetentionDays": 7 },
  "Admin": { "Email": "", "Password": "" },
  "EmailRouting": {
    "DefaultForwardTo": "",
    "Providers": {
      "Cloudflare": { "Enabled": false, "ApiToken": "", "AccountId": "",
                      "Zones": [ { "ZoneId": "", "Domain": "" } ] },
      "Fake": { "Enabled": false, "Domains": [ "example.test" ],
                "Destinations": [ "me@example.test" ] }
    }
  }
}
```

Secrets (`Admin:Password`, `EmailRouting:Providers:Cloudflare:ApiToken`) come from
`dotnet user-secrets` or environment variables (`Admin__Password`, …) — never committed.
`Admin:*` is only used to seed the first Admin when the user table is empty.
`appsettings.Development.json` enables the `Fake` provider and sets a dev-only seed admin
(`admin@example.test`, which is also a Fake destination).

## Auth & users (ASP.NET Core Identity)

Multi-user, built on the out-of-the-box **ASP.NET Core Identity** with EF Core stores in the same
SQLite DB: `AddIdentityCore<AppUser>().AddRoles<IdentityRole>().AddEntityFrameworkStores<…>()
.AddSignInManager()` + the Identity application cookie. `AppUser : IdentityUser` adds
`DisplayName`, `CreatedUtc`, `DefaultForwardTo`. `HideMyEmailDbContext : IdentityDbContext<AppUser>`.

- **No open registration.** `MapIdentityApi` is deliberately NOT used: it always exposes an
  anonymous `/register`. A thin `AuthController` uses `SignInManager`/`UserManager` instead.
- **Roles:** `Admin` and `User`. Admins manage users, run sync, and can see every alias.
- **Bootstrap:** on startup (after migrations), if no user exists, seed an Admin from
  `Admin:Email` + `Admin:Password` (user-secrets/env). App refuses to start if there are no users
  and those settings are empty.
- Cookie: HttpOnly, `SameSite=Strict`, `Secure`-when-HTTPS, sliding 8 h. API returns `401`/`403`,
  never redirects. Identity lockout on (5 failures → 15 min). Login is also rate-limited per IP.
  Password policy: Identity defaults but min length 12.
- Fallback authorization policy: every `/api/*` requires an authenticated user except
  `POST /api/auth/login`. Admin endpoints use `[Authorize(Roles = "Admin")]`.

### Ownership rules

- Every alias has `OwnerId` (FK → `AspNetUsers`, required).
- Non-admins can only list/read/update/delete their own aliases; another user's id returns **404**
  (not 403 — don't leak existence).
- Admins see all aliases (`?ownerId=` filter) and can create aliases for any user (`ownerId` on
  create; defaults to self).
- The aliases page shows an admin their own aliases by default: it sends `ownerId` = self unless
  "All owners" is picked (page URL `?ownerId=all`, which sends no `ownerId`). This is a UI default
  only. The API still returns every alias to an admin who sends no `ownerId`.
- **Forward-to restriction:** a non-admin may only forward to a verified provider destination that
  is their own account email or a plus address of it (`casey@d` allows `casey+anything@d`, never the
  reverse), case-insensitive. Admins may pick any verified destination.
- **Default forward-to:** optional per user, set by admins. It must be verified and permitted for
  that user, and is cleared if a demotion makes it not permitted. The create dialog preselects the
  alias owner's default, then the owner's email, then the first verified destination.
- **Sync** is admin-only. Newly imported aliases are owned by the admin who ran the sync; existing
  aliases keep their owner.
- Deleting a user is blocked (409) while they own aliases; the last Admin can't be deleted or
  demoted.

## Data model (SQLite via EF Core, migrations applied at startup)

Identity tables (`AspNetUsers`, `AspNetRoles`, …) plus:

`EmailAlias`: `Id` (int), `OwnerId`, `Address` (unique, lower-case), `LocalPart`, `Domain`,
`ForwardTo`, `Label`, `Note`, `IsEnabled`, `Provider`, `ProviderRuleId` (unique with Provider),
`Source` (`Created` | `Imported`), `IsMissingAtProvider`, `CreatedUtc`, `UpdatedUtc`,
`LastSyncedUtc`.

Schema changes are EF Core code-first migrations (`Data/Migrations`), applied by
`Database.Migrate()` at startup.

## HTTP API (JSON, camelCase, errors as RFC 7807 ProblemDetails)

| Method & path                       | Body / query | Result |
|-------------------------------------|--------------|--------|
| `POST /api/auth/login`              | `{ email, password }` | `204` + cookie · `401` (also when locked out) |
| `POST /api/auth/logout`             | — | `204` |
| `GET  /api/auth/me`                 | — | `200 UserDto` · `401` |
| `POST /api/auth/change-password`    | `{ currentPassword, newPassword }` | `204` · `400` |
| `GET  /api/users` *(Admin)*         | — | `UserDto[]` |
| `POST /api/users` *(Admin)*         | `{ email, displayName?, password, isAdmin }` | `201 UserDto` · `400` · `409` |
| `PATCH /api/users/{id}` *(Admin)*   | `{ displayName?, isAdmin?, password?, defaultForwardTo? }` (`""` clears the default) | `200 UserDto` · `400` · `404` · `409` last admin |
| `GET  /api/users/{id}/destinations` *(Admin)* | — | `[{ email, verified }]` that user may use, across all providers · `404` |
| `DELETE /api/users/{id}` *(Admin)*  | — | `204` · `404` · `409` owns aliases / last admin / self |
| `GET  /api/providers`               | — | `[{ key, domains: [{ domain }] }]` |
| `GET  /api/destinations`            | `?provider` | `[{ email, verified }]` (non-admins: only their own email and its plus addresses) |
| `GET  /api/aliases`                 | `?search&domain&enabled&ownerId` | `AliasDto[]` newest first (own only unless Admin) |
| `GET  /api/aliases/{id}`            | — | `AliasDto` · `404` |
| `GET  /api/aliases/suggestion`      | `?domain` | `{ localPart, address }` |
| `POST /api/aliases`                 | `{ provider, domain, localPart?, forwardTo, label?, note?, ownerId? }` | `201 AliasDto` · `400` · `403` forwardTo not allowed · `409` dup · `502` |
| `PATCH /api/aliases/{id}`           | `{ label?, note?, isEnabled?, forwardTo? }` | `200 AliasDto` · `403` · `404` · `502` |
| `DELETE /api/aliases/{id}`          | — | `204` · `404` · `502` |
| `POST /api/sync` *(Admin)*          | `{ provider?, domain? }` | `200 SyncResultDto` · `502` |
| `GET  /api/version`                 | — | `200 { version, informationalVersion, environment, isProduction }` · `401` |

`UserDto`: `id, email, displayName, roles: string[], isAdmin, createdUtc, aliasCount,
defaultForwardTo`.

`AliasDto`: `id, address, localPart, domain, forwardTo, label, note, isEnabled, provider,
providerRuleId, source, isMissingAtProvider, ownerId, ownerEmail, createdUtc, updatedUtc,
lastSyncedUtc`.

`SyncResultDto`: `{ imported, updated, unchanged, skipped, missingAtProvider, errors: string[] }`.

`forwardTo` omitted on create ⇒ the owner's `defaultForwardTo`, else `EmailRouting:DefaultForwardTo`
(admin callers only), else the caller's email.
`localPart` omitted on create ⇒ server generates one (`word.word.NNN`-style, lower-case,
`[a-z0-9._-]`, 3–64 chars). Supplied local parts are validated to the same charset.
`label`/`note`/`isEnabled` changes that the provider can represent (`name`, `enabled`,
`forwardTo`) are pushed to the provider; `note` is local only.

## Environments & hosting

| | DEV | PROD |
|---|---|---|
| Public URL | `http://hidemyemail.gouws.devlocal:5180` (.NET) | e.g. `https://hidemyemail.example.org` |
| App listens on | `http://hidemyemail.gouws.devlocal:5180` (Kestrel, `launchSettings.json`) | `http://+:8088` inside the Docker container |
| Webpack dev server | `http://hidemyemail.gouws.devlocal:3180` — **internal only, never browsed directly** | n/a |
| TLS | none | terminated by Nginx Proxy Manager → container `:8088` |

**Every request hits .NET.** `hidemyemail.gouws.devlocal` resolves to `127.0.0.1` via `/etc/hosts`.

`AllowedHosts` defaults to `hidemyemail.gouws.devlocal;localhost`. In PROD, set it in `.env` to the
public hostname plus `localhost` (the container health check uses `localhost`). Any other host gets
a 400.

- `/api/*` and `/healthz` are handled by controllers and endpoints. Unknown `/api/*` returns 404
  and never index.html.
- Every other path goes to the SPA through `UseSpa`, placed **last** in the pipeline and inside
  an `app.MapWhen(!/api && !/healthz, …)` branch. `UseSpa` is terminal: middleware registered
  after it never runs.
  - **DEV:** `spa.UseProxyToSpaDevelopmentServer("http://hidemyemail.gouws.devlocal:3180")`.
    Webpack has **no `/api` proxy**. Its HMR websocket is pointed back through .NET
    (`client.webSocketURL` = `ws://hidemyemail.gouws.devlocal:5180/ws`), which the SPA proxy
    forwards.
  - **PROD:** `UseSpaStaticFiles` serves the built `ClientApp/dist` from the publish output.
    `index.html` is served `no-store`; hashed bundles are cached long-term.
- One container, not a separate frontend.
- **Reverse proxy:** `UseForwardedHeaders` (`X-Forwarded-For`, `X-Forwarded-Proto`; not
  `X-Forwarded-Host`) runs right after the security headers. `ReverseProxy:KnownProxies` (IPs) and
  `ReverseProxy:KnownNetworks` (CIDRs) restrict trust to those sources. When both are unset any
  source is trusted, because NPM sits on the Docker network with an unpredictable IP; startup then
  logs a warning, and port 8088 must only be reachable from the proxy. Cookie
  `SecurePolicy = SameAsRequest`, so the cookie is `Secure` in PROD (forwarded `https`) and still
  works on plain-http DEV.
- **Security headers** on every response: `X-Content-Type-Options: nosniff`,
  `Referrer-Policy: no-referrer`, `X-Frame-Options: DENY`, plus a strict `Content-Security-Policy`
  everywhere except Development (webpack HMR needs eval and websockets).
- **CSRF:** unsafe `/api/*` requests (POST/PUT/PATCH/DELETE, including login) must send
  `X-Requested-With: fetch`, or get `400` ProblemDetails. 401/403 still take precedence.
- **No HTTPS redirection / HSTS in the app.** NPM owns TLS.
- **Persistence:** `/data` volume holds the SQLite DB (`Data Source=/data/hidemyemail.db`) and the
  **ASP.NET Data Protection key ring** (`PersistKeysToFileSystem("/data/keys")`, configured via
  `DataProtection:KeysPath`). Without persisted keys every container restart logs everyone out.
- **Backups:** see [Database backups](#database-backups).
- Health: `GET /healthz` (anonymous, 200 when the DB is reachable) for the Docker `HEALTHCHECK`.

### Docker

- `Dockerfile` at the repo root is multi-stage: `node:24` builds ClientApp, then
  `mcr.microsoft.com/dotnet/sdk:10.0` publishes, then `mcr.microsoft.com/dotnet/aspnet:10.0` runs.
  The runtime image uses a non-root user, `ASPNETCORE_HTTP_PORTS=8088`, `EXPOSE 8088`,
  `VOLUME /data`, and `ASPNETCORE_ENVIRONMENT=Production`.
- `docker-compose.yml` maps `8088:8088`, bind-mounts `./data` on `/data` (must be owned by UID
  1654), and supplies secrets through an `.env` file (git-ignored; `.env.example` committed).
  `docs/deploy/server.docker-compose.yml` is the server copy (pulls
  `HIDEMYEMAIL_IMAGE:HIDEMYEMAIL_VERSION` from its `.env`, no build).
- The image name is `HIDEMYEMAIL_IMAGE` (default `gouws.hidemyemail`, local only).
  `docker-compose-build.sh` tags it with the GitVersion SemVer. `.git` is not in the build context, so
  the version is passed in as build args and GitVersion is disabled inside the image build.
- `.dockerignore` excludes bin/obj/node_modules/dist/data/*.db/.git.
- Migrations run at container start. Back up `/data` before upgrading an image.

### Database backups

Ported from another app of mine (`Services/DatabaseBackup/`).

- `DatabaseBackupService` (a `BackgroundService`) checks every minute. A backup is due when the
  newest backup file is older than `BackupIntervalSeconds` (default 86400). This is a rolling 24h,
  not a fixed time of day. The first backup runs at startup when none exist.
- Uses SQLite's online backup API, never `File.Copy`, so committed rows still in the `-wal` file
  are captured. The source opens `ReadWrite`, so a missing DB is never created. An in-memory DB
  is skipped.
- Files: `hidemyemail-backup-yyyyMMddTHHmmssZ.db` (UTC). Each is written as
  `hidemyemail-backup.tmp` and then renamed, so a partial write never counts as a backup.
- Retention: files whose **filename** timestamp is older than `BackupRetentionDays` (default 7)
  are deleted. Only exact-pattern names are touched, and mtime is ignored.
- `Backup` settings are re-read every tick, so changes apply without a restart. The interval is
  clamped to at least 60s and retention to at least 1 day.
- Locations: DEV `src/Gouws.HideMyEmail.Web/backups` (git- and docker-ignored). PROD
  `/data/backups`, i.e. `./data/backups` beside the server compose file.
- Backups hold the DB only, not the Data Protection keys in `/data/keys`. Restoring without the
  keys only logs everyone out.
- Integration tests (`HideMyEmailFactory`) set `BackupEnabled=false` and a temp `Directory`.
- **Restore:** stop the container, copy a backup over `data/hidemyemail.db`, delete any
  `hidemyemail.db-wal` / `-shm` beside it (a stale WAL would replay onto the restored file), then
  start it. Migrations bring an older backup up to the current schema.
