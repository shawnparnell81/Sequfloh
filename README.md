# TORQ'D

Quality, engineering and shop-floor system. ASP.NET Core API (.NET 10), React + TypeScript (Vite), PostgreSQL.

## Phase 1: Foundations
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

## Phase 2: Files
- File Explorer-style folders. Every file and folder keeps exactly the name it was given; the system never renames.
  Names are unique per folder ignoring case. A same-name upload is never renamed: the person picks "save as new version" or skip.
- Upload files or whole folders (button or drag and drop from the desktop), import a zip as folders and files,
  export any folder (or everything) as a zip with the same names and structure.
- Drag a file or folder row onto a folder or the folder path to move it. A folder can't be moved inside itself.
- Versions: every version is kept and downloadable. Check-out locks a file for everyone else until the holder
  checks it in (optionally with the edited file and a note) or undoes it; `files.release` lets an Admin-chosen role release someone else's.
- Preview: PDF and images inline; Excel (every sheet, saved values), CSV and Word text. Downloads are always the original bytes.
- Search: folders and files by name, exact-name hits for scanners.
- Permissions (Admin assigns to roles): `files.view`, `files.upload`, `files.edit` (rename/move), `files.delete`, `files.release`.
  Roles created before Phase 2 don't have these until Admin adds them to the role.
- Storage: local disk in development (`App_Data/files`), any S3-compatible store such as Cloudflare R2 in production (config only).
- ONLYOFFICE connector: signed editor config, signed content link and a signed save callback that saves edits as a new version.
  It reports "not configured" until `DocumentServer__Url`, `DocumentServer__JwtSecret` and `DocumentServer__AppUrl` are set.
  Untested against a real document server until it exists.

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
dotnet test server/Torqd.Tests      # API: Phase 1 plus files: names, folders, versions, check-out, zip, previews, permissions, connector tokens
cd web && npm test                  # tabs, scanner detection, Ask button position, file helpers
```
API tests use `TORQD_TEST_DB` if set, otherwise `Host=localhost;Port=5544;Database=torqd_test;Username=torqd`.
The test database is wiped before each test.

## Configuration
| Key | Purpose |
| --- | --- |
| `ConnectionStrings__Default` | PostgreSQL connection string |
| `Database__MigrateOnStart` | Apply migrations at start (default true) |
| `DocumentServer__Url`, `DocumentServer__JwtSecret` | ONLYOFFICE Docs server, once it exists |
| `DocumentServer__AppUrl` | Public address of this app, so the document server can fetch files and save back |
| `Storage__Provider` | `Local` (default) or `S3` |
| `Storage__LocalPath` | Folder for local storage (default `App_Data/files`) |
| `Storage__ServiceUrl`, `Storage__Bucket`, `Storage__AccessKeyId`, `Storage__SecretAccessKey` | S3-compatible storage (R2: `https://<account>.r2.cloudflarestorage.com`) |
| `Files__MaxUploadMb`, `Files__MaxImportMb`, `Files__MaxImportEntries` | Upload and zip import limits |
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
