# Gouws.HideMyEmail

Self-hosted "Hide My Email" alias manager: .NET 10 API + React SPA, with Cloudflare Email Routing
as the provider. Read `docs/architecture/overview.md` before changing anything structural. It is
the spec and API contract. Keep it up to date when behaviour changes.

## Layout
- `src/Gouws.HideMyEmail.slnx`
- `src/Gouws.HideMyEmail.Web/`: API + SPA host (Identity, EF Core SQLite, `EmailRouting/` providers)
- `src/Gouws.HideMyEmail.Web/ClientApp/`: React 19 + MUI 7, webpack, Jest, Playwright (`e2e/`)
- `src/Gouws.HideMyEmail.Web.Tests/`: xUnit, unit + WebApplicationFactory integration
- `Dockerfile`, `docker-compose.yml`, `.env.example`: PROD container (local build/run)
- `docker-compose-build.sh`: versioned image build/push. `HIDEMYEMAIL_IMAGE` sets the image name;
  unset builds a local `gouws.hidemyemail` and skips the push
- `docs/deploy/server.docker-compose.yml`: server compose file
- `GitVersion.yml` + `GitVersion.MsBuild` (`src/Directory.Build.props`): versioning

## Commands
| What | Command |
|---|---|
| Build | `dotnet build src/Gouws.HideMyEmail.slnx -m:1` |
| Backend tests | `dotnet test src/Gouws.HideMyEmail.slnx -m:1` |
| Frontend tests | `npm --prefix src/Gouws.HideMyEmail.Web/ClientApp test -- --ci` |
| Frontend gates | `npm --prefix src/Gouws.HideMyEmail.Web/ClientApp run <script>` for each of `typecheck`, `lint`, `format:check`, `build` |
| E2E | `npm --prefix src/Gouws.HideMyEmail.Web/ClientApp run e2e` |
| DEV run | `npm --prefix …/ClientApp start`, then `dotnet run --project src/Gouws.HideMyEmail.Web --launch-profile http` |
| Image build (user runs) | `./docker-compose-build.sh` (prompts to push/start) |
| Image build + push (user runs) | `./docker-compose-build.sh --push-images` (needs `HIDEMYEMAIL_IMAGE`) |

Agents' shells default to an older nvm Node, so plain `npm` is the wrong version. Run `nvm use`
in the user's terminal, or call the binaries by path:
`~/.nvm/versions/node/v24.21.0/bin/node ~/.nvm/versions/node/v24.21.0/lib/node_modules/npm/bin/npm-cli.js <args>`.

Babel doesn't type-check, so always run `typecheck` as well as Jest.

`dotnet build` needs at least one git commit (GitVersion). Without one, or wherever GitVersion
fails, pass `-p:DisableGitVersionTask=true`.

## DEV topology
- Browse `http://hidemyemail.gouws.devlocal:5180`. Every request hits .NET, and non-`/api` paths
  are proxied to webpack on `:3180`. Never browse `:3180` directly, and don't add a webpack
  `/api` proxy.
- Dev login `admin@example.test` / `Dev-Admin-Passw0rd!`. The Fake provider (`example.test`)
  replaces Cloudflare in DEV. Delete `src/Gouws.HideMyEmail.Web/hidemyemail.db` to reset.
- PROD: Docker, http `:8088`, behind Nginx Proxy Manager (e.g. `https://hidemyemail.example.org`).
  `AllowedHosts` in `.env` must list the public hostname and `localhost` (health check). The
  `./data` bind mount on `/data` (owned by UID 1654) holds the DB, Data Protection keys and
  `backups/`.
- Backups: `Services/DatabaseBackup/`, ported from another app of mine.
  Every 24h, 7 days retained, `Backup` config section. DEV writes to
  `src/Gouws.HideMyEmail.Web/backups`. Tests must keep `Backup:BackupEnabled=false` in
  `HideMyEmailFactory`. Details and restore steps are in the overview.

## Sandbox gotchas
- Always pass `-m:1` to `dotnet build`/`test`. MSBuild worker nodes need named pipes, which the
  sandbox denies.
- Dev servers and `npm run e2e` must run **outside the sandbox**. It has its own network
  namespace, so Chrome gets `ERR_CONNECTION_REFUSED`.
- E2E starts its own servers on 5180/3180 with a throwaway DB, so ask before stopping dev
  servers that are already running.
- Playwright uses the system Chrome (`/usr/bin/google-chrome-stable`). Never run
  `playwright install`.
- Use `command npm install`. The user's `npm install` is wrapped by 1Password `op run`.
- Don't run docker commands. The user runs them.

## Rules
- Public NuGet/npm packages only.
- Schema changes go through EF Core migrations in `Data/Migrations` (generated with `dotnet ef`,
  local tool in `src/.config`). They are applied automatically at startup. Never hand-write or
  hand-edit them.
- New email service: implement `IEmailRoutingProvider` + an options class, and register with
  `AddEmailRoutingProvider<,>`. Nothing else should change.
- Provider first, then DB. Compensating delete on DB failure. Sync never deletes local rows.
- Security invariants, each covered by tests. Keep them:
  - other users' aliases return 404
  - admin-only endpoints are users and sync
  - non-admins forward only to their own email or its plus addresses, and can't use reserved
    local parts
  - unsafe `/api` methods require `X-Requested-With: fetch` (`client.ts` sends it)
  - Production uses a CSP with no inline scripts or eval
- Mobile: dialogs go through `ResponsiveDialog`. Touch targets are ≥44px and inputs ≥16px.
  `e2e/mobile.spec.ts` enforces this.
- Style: C# uses tabs, 100 cols (`.editorconfig`). TS uses Prettier (`ClientApp/.prettierrc`).
- Regression tests must be shown to fail (break the code, watch the failure, restore).
- Node is pinned to 24.21.0 / npm 11.19.0: `.nvmrc` (`nvm use`), Dockerfile `node:24.21.0` and
  `ClientApp/package.json` `engines` must match the npm that generated `package-lock.json`; a
  different npm in the image makes `npm ci` reject the lock. Upgrade all of them together.
