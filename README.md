# Gouws.HideMyEmail

Self-hosted "Hide My Email": create throwaway forwarding addresses on your own domains from a web
admin panel, and have them configured automatically on Cloudflare Email Routing.

- .NET 10 API + ASP.NET Core Identity (multi-user, Admin/User roles), SQLite via EF Core.
- React 19 + MUI 7 admin panel in `src/Gouws.HideMyEmail.Web/ClientApp`.
- Pluggable email-routing providers (`IEmailRoutingProvider`): Cloudflare, plus an in-memory Fake
  for local dev.

Design, API contract and rules: [docs/architecture/overview.md](docs/architecture/overview.md).

## Run locally (DEV)

`hidemyemail.gouws.devlocal` must resolve to `127.0.0.1` (`/etc/hosts`).

1. `npm --prefix src/Gouws.HideMyEmail.Web/ClientApp install`
2. `npm --prefix src/Gouws.HideMyEmail.Web/ClientApp start` (webpack on :3180 — don't browse it)
3. `dotnet run --project src/Gouws.HideMyEmail.Web --launch-profile http`
4. Browse <http://hidemyemail.gouws.devlocal:5180>. Login `admin@example.test` /
   `Dev-Admin-Passw0rd!`.

All requests hit .NET; non-`/api` paths are proxied to webpack. DEV uses the Fake provider
(domain `example.test`), so no Cloudflare account is needed. The dev DB is
`src/Gouws.HideMyEmail.Web/hidemyemail.db` — delete it to reset.

To use real Cloudflare in DEV, set secrets with `dotnet user-secrets` in the Web project
(same keys as `.env.example`, `:` instead of `__`).

## Tests

| Suite | Command |
|---|---|
| Backend (xUnit: unit + WebApplicationFactory integration) | `dotnet test src/Gouws.HideMyEmail.slnx` |
| Frontend (Jest + Testing Library) | `npm --prefix src/Gouws.HideMyEmail.Web/ClientApp test` |
| End-to-end (Playwright, system Chrome) | `npm --prefix src/Gouws.HideMyEmail.Web/ClientApp run e2e` |

E2E starts its own .NET + webpack servers on 5180/3180 with a throwaway DB, so stop any running
dev servers first. It uses `/usr/bin/google-chrome-stable` (override with `HME_E2E_CHROME`).

## Cloudflare setup

The examples use `example.org`; replace it with your own domain.

Aliases live on `mail.example.org` (e.g. `test-address1@mail.example.org`), a subdomain of the
`example.org` zone.

1. **Alias domain:** in Cloudflare → `example.org` → Email Routing → Settings → *Subdomains*, add
   `mail.example.org` and let Cloudflare create its MX/SPF records.
2. **Forward-to (destination) addresses:** add them in Cloudflare → Email Routing →
   *Destination addresses*, and click the verification link Cloudflare emails to each one. There
   is no screen for this in the app. It reads the list live from Cloudflare, and only verified
   addresses can be picked. Add each user's login email here too, because a non-admin can only
   forward to their own email or its plus addresses (`you+tag@…`).
3. Create an API token (My Profile → API Tokens → Create Token → Custom token) with:
   - *Zone → Email Routing Rules → Edit*
   - *Zone → Zone → Read*
   - *Account → Email Routing Addresses → Read*

   Zone resources: *Specific zone → example.org*. Account resources: your account.
4. In `.env`:
   ```
   EmailRouting__Providers__Cloudflare__Enabled=true
   EmailRouting__Providers__Cloudflare__ApiToken=<token>
   EmailRouting__Providers__Cloudflare__AccountId=<account id>
   EmailRouting__Providers__Cloudflare__Zones__0__ZoneId=<example.org zone id>
   EmailRouting__Providers__Cloudflare__Zones__0__Domain=mail.example.org
   EmailRouting__DefaultForwardTo=<your verified inbox>
   EmailRouting__Providers__Cloudflare__Destinations__0=<verified inbox 1>
   EmailRouting__Providers__Cloudflare__Destinations__1=<verified inbox 2>
   ```
   `Destinations` is optional; leave it out to read the verified addresses live from Cloudflare.
   Set it only if the token lacks *Email Routing Addresses → Read*, which shows up as a 403 on the
   Forward to list. The app then uses the list instead of that API, so keep it in step with
   Cloudflare.
   `Domain` is the alias domain, not the zone name. To offer more alias domains, add
   `Zones__1__…` entries; several entries can share the same zone id.
5. Log in as admin and press **Sync from provider** to import existing `@mail.example.org` rules.
   Rules for other addresses in the zone (e.g. `@example.org`) are skipped and left alone.

## Deploy (PROD — Docker behind Nginx Proxy Manager)

The image is tagged with the GitVersion SemVer (`GitVersion.yml`: tags and branch names), so the repo
needs at least one commit. Its name comes from `HIDEMYEMAIL_IMAGE`, e.g.
`registry.example.org/gouws.hidemyemail`. Leave that unset to build a local `gouws.hidemyemail` image
and skip the push.

**First-time server setup** (in e.g. `/opt/hidemyemail/`):

1. Copy [docs/deploy/server.docker-compose.yml](docs/deploy/server.docker-compose.yml)
   there as `docker-compose.yml`.
2. Copy `.env.example` there as `.env` and fill it in (seed admin + Cloudflare). Set `AllowedHosts`
   to your public hostname plus `localhost`, or every request gets a 400. Add `HIDEMYEMAIL_IMAGE` and
   `HIDEMYEMAIL_VERSION` (the image name and tag to run).
3. `sudo mkdir -p data && sudo chown 1654:1654 data` (the container runs as non-root UID 1654).
4. In Nginx Proxy Manager (NPM): proxy host `hidemyemail.example.org` →
   `http://<docker-host>:8088`, SSL on, websockets not required.
5. After first login, remove `Admin__Password` from `.env` (only used to seed the first admin).

**Build and deploy** (from the repo root):

- `./docker-compose-build.sh`: build and tag locally; it then asks whether to push (only when
  `HIDEMYEMAIL_IMAGE` is set) and whether to start the local containers. Before the first local
  start, create `.env` and run `sudo mkdir -p data && sudo chown 1654:1654 data` in the repo root.
- `HIDEMYEMAIL_IMAGE=registry.example.org/gouws.hidemyemail ./docker-compose-build.sh --push-images`:
  build and push without prompts.
- On the server, set `HIDEMYEMAIL_VERSION` in `.env` to the new version, then run
  `docker compose pull && docker compose up -d`.

**Good to know:**

- Container listens on http 8088. TLS, HSTS and the public hostname belong to NPM.
- The `./data` bind mount (`/data` in the container) holds the SQLite DB and the Data Protection keys (auth cookies). **Back it up
  before upgrading** — EF migrations run automatically at startup. Treat backups as secret: the
  key ring can mint login cookies.
- The app backs up the DB to `./data/backups` every 24h and keeps 7 days (`Backup` section).
  Restore steps: `docs/architecture/overview.md` → Database backups.
- **Lock down port 8088.** The app trusts `X-Forwarded-*` from any source unless
  `ReverseProxy__KnownNetworks__0` / `ReverseProxy__KnownProxies__0` is set. Either set it to
  NPM's network, or make 8088 reachable only by NPM (e.g. `127.0.0.1:8088:8088` when NPM is on
  the same host, or a shared Docker network with no published port).
- Keep at least two admin accounts: repeated failed logins lock an account for 15 minutes.

## Adding another email-routing service

1. Implement `IEmailRoutingProvider` under `src/Gouws.HideMyEmail.Web/EmailRouting/<Name>/`.
2. Add an options class (with `Enabled`) and register it with
   `AddEmailRoutingProvider<TProvider, TOptions>("EmailRouting:Providers:<Name>")`.
3. Add its section to `appsettings.json` / `.env.example`. Nothing else changes.
