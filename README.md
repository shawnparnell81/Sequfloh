# TORQ'D

Quality, engineering and shop-floor system. ASP.NET Core API (.NET 10), React + TypeScript (Vite), PostgreSQL.

## Phase 1: Foundations (this build)
- First-run setup: the first account gets every permission through a role you name. Nothing else is predefined.
- Sign-in with secure cookies, rate-limited login, and a request header that blocks cross-site form posts.
- Admin: users, roles and permissions. Roles are data; Admin picks which permissions each role carries.
  A change that would leave nobody able to manage roles is refused.
- Audit trail: Admin only, off by default. When on, it records changes (create, edit, delete, settings), never reads or clicks.
- Design system and shell: station rail, open-page tabs (always on, remembered per browser), hero headers,
  phone bottom dock, print styles that print only the document.
- Scan-or-search bar: global search, Ctrl K, USB/Bluetooth keyboard-wedge scanners from anywhere on the page,
  and phone camera scanning.
- Shared record bar: Print, Edit, Delete and Cancel on every record. Lists have Print.
- Movable Ask button: drag it anywhere, the spot is remembered. Ask stays off until an assistant key is configured.
- Document server (ONLYOFFICE) and assistant are wired to config only and report "not configured" until set.
- Stations built in later phases show which phase builds them and show no data.

## Run locally
Requirements: .NET 10 SDK, Node 24, PostgreSQL 17.

```bash
# 1. a throwaway local database
initdb -D ./localdb -U torqd --auth=trust
pg_ctl -D ./localdb -o "-p 5544" start
createdb -h localhost -p 5544 -U torqd torqd_dev
createdb -h localhost -p 5544 -U torqd torqd_test

# 2. web app (builds into the API's wwwroot)
cd web && npm ci && npm run build && cd ..

# 3. API (applies migrations on start), then open http://localhost:5080
cd server/Torqd.Api
ASPNETCORE_ENVIRONMENT=Development ASPNETCORE_URLS=http://localhost:5080 dotnet run --no-launch-profile
```

For live frontend editing run `npm run dev` in `web` (http://localhost:5173, proxies `/api` to 5080).

## Tests
```bash
dotnet test server/Torqd.Tests      # API: setup, sign-in, permissions, records, lockout guard, audit, search, config
cd web && npm test                  # tabs, scanner detection, Ask button position
```
API tests use `TORQD_TEST_DB` if set, otherwise `Host=localhost;Port=5544;Database=torqd_test;Username=torqd`.
The test database is wiped before each test.

## Configuration
| Key | Purpose |
| --- | --- |
| `ConnectionStrings__Default` | PostgreSQL connection string |
| `Database__MigrateOnStart` | Apply migrations at start (default true) |
| `DocumentServer__Url`, `DocumentServer__JwtSecret` | ONLYOFFICE Docs server, once it exists |
| `Assistant__Provider`, `Assistant__ApiKey`, `Assistant__DailyLimit` | Ask assistant; off while the key is empty |
| `Auth__LoginAttemptsPerMinute` | Login attempts per IP per minute (default 10) |

## Hosting
`render.yaml` describes a free staging service (not deployed). Production stays on the existing hosting only when
it is decided to switch over.

## Migrations
```bash
dotnet tool restore
cd server/Torqd.Api && dotnet ef migrations add <Name> -o Data/Migrations
```
