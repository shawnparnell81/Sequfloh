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
- Master files (the files behind Engineering's Master Documents and Master Equipment List tabs) and the files in the Procedures folder are edited directly in the editor: no check-out, a check-out never blocks them, and saving writes into the current version without changing its number (who saved and when stays on the version and in the audit trail). The two master files have no Check out, Check in or Undo check-out buttons; Procedures files still have them. Other files still get a new version on each editor save, and people who open the same file while someone is already in it join that same editing session until the last person closes.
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

## Phase 3: Engineering
- Product lines: add, rename, drag to reorder, leave out of the rail and show again. A line with parts can't be deleted.
- Part Master: product-line rail with part counts (left-out lines at the bottom), search, filters (All, No drawing, Linked,
  Changed this week) with live counts, inline add and edit (double-click a row), side panel with Print/Edit/Cancel/Delete and link actions,
  full part record page, Export CSV/Excel, Delete all in a line (type the line name to confirm).
- Parts import (Excel or CSV, drag and drop or button): finds the header row and the Part number, Description, Drawing number,
  Customer and Notes columns, shows a preview (add, skip, not usable, with reasons) and saves only on confirm.
  Values are kept exactly as written; existing parts are never overwritten; importing never links drawings.
- Link drawings (Part Master) / Link parts (Drawings and each drawing): runs only when pressed. Preview of matches, parts with no
  matching drawing, parts with no Drawing number and parts already linked; untick any match; nothing is saved until Save links.
  Matching is the part's Drawing number against drawing numbers, ignoring case and outer spaces only. Each pair is re-checked on save.
  Drawings are never changed by linking. Manual link, change link and unlink stay available.
- Drawings: import files or a whole folder; the person confirms each drawing number (starts as the file name without its extension),
  types the revision if known (never read from the file name) and picks the status. Files keep their exact names.
  Drawing record: PDF and image viewing, Revise (file + typed revision + status), set any revision Draft/Released/Superseded,
  check out to edit on the desktop, linked parts, Print/Edit/Cancel/Delete.
- Markups: pen, box and pinned notes on a separate layer per revision; the drawing file is never changed.
- Revision history: product lines, then each line's drawings and their revision trail.
- Work instructions: company number, title, line and typed revision with the file; Submit, Approve and sign (name and time),
  Reject with a reason, Revise (back to Draft), Archive and Restore.
- Search and scanner: parts, drawings and work instructions; exact matches first.
- Permissions (Admin assigns): `engineering.view`, `lines.manage`, `parts.edit`, `parts.delete`, `parts.link`, `drawings.add`,
  `drawings.edit`, `drawings.revise`, `drawings.delete`, `wi.edit`, `wi.approve`, `wi.delete`. Existing roles need these added.

## Phase 4: Work orders, Shop Floor and Time

- **Work order types** (Admin → Work order types): name, prefix, next number, color, on/off and what the type brings (standard, repair or FAI). Numbers are `PREFIX-0001`, handed out per type; the next number can be set so numbering carries on from an older system. A type with orders can be turned off but not deleted. "Start with the plan's types" pre-fills the names from the plan; Admin types every prefix.
- **New work order**: pick the type, description, part (type or scan), customer, quantity, notes. **Include sign-off** is off unless turned on for that order; when on, the order can't close until someone with sign-off permission signs it.
- **Repair orders**: a parts list (part number, description, quantity, notes; drag to reorder; no inventory link) and a work instruction dropdown of the saved work instructions, with "Don't include" as the default.
- **FAI orders**: the drawing comes only from the part's existing manual link, with the newest released revision (or the newest revision if none is released) captured on the order. No link means no drawing; nothing is guessed. The validation form dropdown lists the Forms library (see Phase 5).
- **Full-window documents**: on an order, the drawing, work instruction and validation form each open in their own full-screen window (no rail, no tabs). Drawings get zoom, fit width, markups on/off, print and download. Opening the validation form makes the order's own copy of the blank (once) under the blank's exact name; the blank is never written to. With the document server configured, Excel and Word copies open in ONLYOFFICE's full desktop layout with the ribbon across the top, and saves go back to the order as new versions. Until then the window shows the full-screen preview with Download and **Upload filled copy** (saves back to the order as a new version).
- **Shop Floor** (home): every open order is listed the moment it is made, in New / In work / On hold lanes plus Closed today, with live counters, type filters, Mine, crew avatars and running clocks. Claim, join, clock on and off, hold, resume, close, print traveler, edit, cancel and delete from the card. "On the floor" shows who is clocked in and on what. The board refreshes every 10 seconds (live push arrives with Messages in Phase 7).
- **Crew and closer**: claiming, joining, being assigned or logging time puts a person on the crew. Closing records the closer and stops every clock on the order. Hold and cancel stop clocks too.
- **Travelers**: printable traveler with a Code 128 barcode of the order number; scanning it into the search bar opens the order.
- **Time**: one running clock per person (starting another stops the first). Clock on general work from the Time station; order clocks start from the order. Weekly timesheet, add past time, correction requests that change nothing until approved, edit and delete for people who manage time, CSV export. Entries can't overlap or end in the future.
- **Part Master**: "Drag drawings onto parts" opens a drawing tray; drop a drawing on a part row to link it. Replacing an existing link asks first. Drawings are never changed.
- **Permissions** (Admin assigns): see work orders, create, edit, work on the floor, close/reopen, cancel, delete, sign off, manage types; track my time, manage everyone's time.
- Work order files live on the order and never show in the File Explorer or its search. Work orders are in global search; an exact number (a scan) comes first.

## Phase 5: Forms
- **Blank forms library** (Forms station): upload Excel, Word or PDF blanks under their exact file names, give each a title, kind (general, validation, FAI), category and description, and drag the cards to reorder them. Blanks have versions (a new version must keep the same file type). A blank with filled copies can be retired but not deleted. **Export package** zips the library (`torqd-forms.json` plus the files under their exact names). **Import package** shows a preview first and skips titles that already exist. Assignments are never imported.
- **Filled forms**: Fill makes a copy of the blank's current version under the same exact name, linked to the blank and to the order when there is one. The status goes Draft → Submitted → Signed off. Only a Draft can be edited (ONLYOFFICE or Upload filled copy); Reopen sends it back to Draft. The same person can submit and sign off.
- **Copy to reuse**: start a new Draft from any filled copy. The data comes along and the record shows "Copy of …".
- **Product-line assignments** (Forms → Product-line assignments, or Admin → Form assignments): people pick the validation and FAI forms for each line. Nothing is assigned automatically. On an FAI order, the dropdown lists that line's assigned forms first, then the other validation and FAI forms, and never preselects one.
- **Saving a completed form**: after Submit, a prompt asks where to save it. **Save to Files…** lets you pick any folder. If a file with that name is already there, you can save it as a new version of that file or pick another folder. The order keeps its link. **Save to my computer** opens the browser's Save dialog (`showSaveFilePicker`) where it's supported and downloads otherwise, always under the exact name.
- **Work orders with time can't be deleted**: Delete is greyed out with the reason; Cancel still works and the time stays counted (the API returns 409 too).
- **Sign-in**: the sign-in cookie lasts only for the browser session, so closing the browser signs you out. **Remember me** stores only the email.
- **Tab restore** (Admin → Sign-in): sign back in within the set window (default 30 minutes, 0–1440) and your tabs come back where you left them. After that they're cleared.
- **Permissions**: see forms, manage blanks, assign to product lines, fill, sign off, delete filled forms; sign-in settings.
- Later: the phone fill-in view, and the form builder. The builder enforces the company format rules in `docs/format-policy.md` / `docs/format-policy.rules.json`.

## Phase 6: Projects and chargebacks
Built to `docs/chargeback-rules.md` (Sequfloh's rules). There's no inventory, shipping or receiving: parts and costs on a report are typed in.
- **Projects** (Projects station): name, reference, customer, description and notes; Open, Closed or Cancelled, with print, export to Excel, edit, cancel with a reason, reopen and delete. A project can only be deleted while it has no orders, time, crew sessions or reports; after that you cancel it instead. Add existing orders (an order belongs to one project at a time) or make a **New work order** under the project. **Clock on project** logs time on the project itself, and the Time station's clock and timesheet entries can pick a project too. The record totals hours across the project and every one of its orders, by person and by order. It also has crew sessions and typed cost lines.
- **Crew and day-worker time**: a crew session on an order or a project records start, stop, paused minutes, crew size and lead. Crew hours = (stop − start − paused) × crew size. Orders with crew sessions can't be deleted, like orders with time.
- **Chargeback reports** (Reports station, or **Build chargeback** on a project) are numbered Chargeback 1, 2, … and cover one of four scopes:
  - one work order, linked or typed in;
  - several work orders, each of which can be left out;
  - a project, which takes in all of its orders, adds orders that join it later on save or regenerate, and can include time on the project itself;
  - a period (day, week, month or a custom range), filtered by work order type, product line and project. Time is clipped to the period.
- **Report fields**: supplier and reference, part, task, result with quantities inspected and bad, discovery method, supplier part number, lot codes, root cause, corrective action and notes. There are also typed parts replaced (qty × unit cost) and other cost lines; a project report copies in the project's cost lines.
- **Totals**: total hours = registered people hours + crew hours, and personnel = distinct people with counted time. Running clocks count once they stop. Labor = hours × the hourly rate typed on the report, left blank with no rate. Total = labor + parts + other. Totals are re-worked on every save and on **Regenerate totals**. If time on the orders changes later, the report says "Time changed, regenerate".
- **Sections**: tick which sections appear on screen, in the PDF and in Excel. The defaults come from the rules, and the time log and summaries by type, line, person and status are off by default.
- **Output**: **Save as PDF** opens a full-window paper view that opens the print dialog (pick "Save as PDF"; no PDF library or paid service). **Export Excel** downloads `Chargeback N - Title.xlsx` with only the ticked sections. Cancel takes a reason and keeps the report, shown as void; Reopen brings it back; Delete needs its own permission.
- **Permissions**: projects view, edit and delete; chargebacks view, edit and delete.
- Not built, because TORQ'D has no data for them yet: sub-type and site filters, attachments and photos on reports, pause and hold time, charts, and good/bad quantity summaries.
- Monthly, time and work order reports came in Phase 7.

## Phase 7: Messages and reports
- **Messages** (Messages station, with an unread badge on the rail and the phone dock):
  - Direct messages: one conversation per pair of people.
  - Groups: named, with an owner. Starting groups needs its own permission. The owner (or anyone with that permission) can rename the group and add or remove people, and anyone can leave.
  - Each conversation shows the people in it and its unread count, and the newest messages arrive every few seconds without a refresh (polling, no extra service).
  - **Emoji**: a tray of plain Unicode emoji in the composer, reactions on any message (click again to take yours back), and messages that are only emoji show large.
  - **Files**: attach with the paperclip or drop files onto the conversation. Each file is stored in Files storage with the conversation under its exact name; sending the same name again in that conversation saves it as the next version, and each message keeps the version it sent. Images show inline. **Download** uses the computer's Save dialog where it's supported. **Save to Files…** puts a copy in any File Explorer folder you pick, keeping the name; if the name is taken there, you save it as a new version or pick another folder. The **Files** panel lists every file in the conversation.
  - **Edit and delete** your own messages ("edited" shows). Deleting a message removes its files unless another message still uses them.
  - **Access**: only the people in a conversation can see it, its messages and its files, Admin included. Search finds messages only in your own conversations. Permissions: use messages; start and manage groups; remove other people's messages (recorded in the audit trail).
- **Monthly, time and work order reports** (Reports station, next to Chargebacks). A saved report keeps its period, filters, ticked sections and notes. Its figures are worked out from the work orders, timesheets, crew sessions, chargebacks and forms each time it's opened, printed or exported, so it always matches the records ("Figures as of …"). Numbered per kind: Monthly report 1, Time report 1, Work order report 1.
  - **Monthly**: one calendar month for the whole shop. It shows orders opened, closed and cancelled, average days to close, people, crew and total hours, personnel, and breakdowns by type and product line. It also lists projects active in the month, hours by person, the orders with the most hours, chargebacks made with their totals, and forms submitted and signed off.
  - **Time**: a day, week, month or custom range, filtered by person, type, product line and project. It shows totals, hours by person, by day and by order or project, crew sessions, and every entry (off by default). Days are counted in the time zone the report was made in, and time past midnight is split between the two days. A person filter leaves crew sessions out, because they aren't tied to one person.
  - **Work orders**: orders opened, closed, cancelled or worked in a period, filtered by type, line, project and current status. It shows totals, counts by status now, by type and by line, and the order list with hours in the period.
  - Every report has Print, **Save as PDF** (a full-window paper view and the browser's print dialog), **Export Excel** (`Monthly report N - Title.xlsx`, one sheet per ticked section), Edit, Cancel with a reason, Reopen and Delete (its own permission). Permissions: see, create and edit, delete.
- Not built: a message thread on each work order, @mentions, and scheduled or emailed reports. Dates in the app stay as they are while that decision is open.

## Completed Validation and Development records are locked
- **Mark complete** on a Validation or Development filled form (its record page, or the link on an FAI work order) submits it and locks it. Imported completed Validation and Development forms lock the moment they are imported. Salt spray, supplier, general and FAI forms are not locked.
- A locked record, and the file behind it (including a copy made with Save to Files), can't be edited, saved over, replaced, moved, renamed, archived, checked out, deleted or cancelled by anyone, Admin included. There is no unlock button or permission, and Reopen and Sign-off are refused. The editor opens it view-only. Viewing, printing, downloading, Copy to reuse and Save to Files still work.
- The rule is enforced when the database saves (`AuditInterceptor.GuardLocksAsync`), so no screen, endpoint or import can get around it; the API answers 409 with a plain message. Folder delete and work order delete refuse while they hold a locked record.
- Anything that creates a completed Validation or Development filled form calls `RecordLock.AppliesTo(kind)` and `RecordLock.LockFilledAsync(db, filled, by)` before it saves (the import endpoint does; the X: drive sync should too).
- The change history records the lock (who, when). Built forms whose Document ID subject is VAL or DEV lock when submitted.

## Dates: MM/DD/YYYY everywhere (Shawn's decision, 11/28/2026)
- Every screen, report, print and PDF view, and every Excel and CSV download shows dates as MM/DD/YYYY with a
  zero-padded month and day (11/28/2026), and times as 11/28/2026 8:30 PM.
- One shared formatter on each side: `web/src/lib/dates.ts` (`fmtDay`, `fmtDateTime`, `fmtTime`, `fmtWeekdayDay`, `fmtYmd`;
  Admin's `fmtDate` uses it) and `server/Torqd.Api/Services/DateFormats.cs` (Excel cell formats `mm/dd/yyyy` and
  `mm/dd/yyyy h:mm AM/PM`, CSV text `MM/dd/yyyy h:mm tt`). Excel cells stay real dates.
- Only display and output changed. Stored values are the same (UTC instants, `yyyy-MM-dd` day keys); exported times are
  still UTC and the time CSV says so in its headers. Month names ("November 2026") stay as period titles.
- The rule is also in `docs/format-policy.md` and `docs/format-policy.rules.json` (`appDates`).

## Weeks 21–22: Function parity check and switch-over (prepared locally, not run)
- **Parity check**: `tools/parity-check/parity_check.py` signs in to a local copy and runs the actions in the Page's parity
  table with fake data, then cleans up. It refuses any address but localhost. Results: `docs/parity-check.md`.
  ```bash
  TORQD_CHECK_EMAIL=<local admin test account> TORQD_CHECK_PASSWORD=<its password> python3 tools/parity-check/parity_check.py
  ```
- **Admin › Switch-over** (`settings.manage`): read-only readiness checks on the running copy (mode, schema, R2 storage,
  public address, ONLYOFFICE, Ask, test accounts, a real Admin), the last parity results, and record counts. It never shows
  secrets and never connects to QualGuard IQ, Sequfloh or Render.
- **Plan**: `docs/switch-over.md`: what moves from the 11/26/2026 QualGuard backup (read locally), the switch-over-day
  steps, rollback, the live settings and what's needed from Shawn. The data importer waits for Monday's review of record
  layouts with engineering. Nothing has been deployed or pushed.

## Parity items built before switch-over (Shawn's go, 11/29/2026)
The 9 actions the parity check listed as not built are now built. Last check: 86 passed, 0 failed, 14 checked on screen, 0 not built.
- **Drawings › Move to folder**: flat drawing folders (new, rename, delete when empty), a folder filter, row tick boxes and
  Move. Only the folder changes; drawing numbers, revisions, files and part links stay exactly as they are.
- **Drawings › Delete all** (new permission `drawings.deleteall`): pick a product line or drawing folder, see a preview
  (drawings, revisions, part links, work orders, anything checked out), then type the exact count. Refused while any is
  checked out. Work orders keep the drawing number and revision they recorded. No other drawing is touched.
- **Work instructions › Signature on approval**: the approver re-enters their password, types their name as their
  signature and picks what it means. The signature, meaning, time and signed revision are kept; a new revision clears them.
- **Files › Share** (`files.share`) and **Reports › Share** (`reports.share`): an expiring link (1–30 days), optionally
  only for signed-in people, that can be turned off. A file link downloads the current version under its exact name; a
  report link is read-only with Print, Excel and CSV. Only a fingerprint of the link is stored, so it's shown once.
- **Files › Archive and Restore** (`files.archive`): an archived file keeps every version but is left out of the folder,
  search and folder exports, and its share links stop. "Archived here" in Explorer lists them.
- **Reports › Export CSV**: the same sections as the Excel file, MM/DD/YYYY dates, UTF-8 for Excel, formula-safe cells.
- **Reports › Schedule** (`reports.schedule`): daily, weekly or monthly at a set hour in the report's time zone, covering
  the period just finished or the saved period, as Excel or CSV. Each run is saved on the report to download, and
  emailed to the chosen people when email is set up. Run now is there too. The in-app scheduler checks every minute.
- **Admin › Users › Invite by email**: name, email, roles and how long the link works (1–30 days, once). With email set
  up it's emailed; either way Admin gets the link to copy. The person picks their own password.
- **Email is free and optional**: the shop's own SMTP server (`Email__*`). Without it nothing is sent, invites give a
  link to copy and scheduled runs are kept on the report. No paid service and no new package (System.Net.Mail).
- Existing roles don't get the five new permissions automatically; Admin ticks them in Roles.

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
dotnet test server/Torqd.Tests      # API: Phase 1-2 plus lines, parts, parts import, Link drawings, drawing import, revisions, markups, WIs, work orders, time, forms, sign-in, projects, crew sessions, chargebacks and their totals, messages (access, files and versions, unread, groups), monthly, time and work order reports, date formats, switch-over checks, drawing folders and delete all, WI signatures, file archive and share links, report CSV, share and schedules, invites
cd web && npm test                  # tabs, scanner detection, Ask button position, file and engineering helpers, forms, save to computer, tab restore, chargeback periods and cost preview, message and report helpers, shared date formatter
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
| `Email__Host`, `Email__Port` (587), `Email__UseSsl` (true), `Email__UserName`, `Email__Password`, `Email__From`, `Email__FromName` | Optional: the shop's own SMTP server for invites and scheduled reports. Off while `Email__Host` or `Email__From` is empty |
| `App__PublicUrl` | Address put in invite and share links (default: the address the request came in on) |
| `Reports__SchedulerEnabled` | Run scheduled reports in this app (default true) |

## Hosting
`render.yaml` describes a free staging service (not deployed). Production stays on the existing hosting only when
it is decided to switch over.

## Demo service
`render-demo.yaml` is a separate free Render web service that deploys from the `torqd-demo` branch. It is not the
production service and it is not merged into `torqd-app`. Set `DEMO_MODE` to `true`. On an empty database the app
migrates, then loads fictional parts, drawings, documents, and work orders. Outbound mail, NetSuite, and the X: drive
sync endpoints stay off. File bytes are stored in Postgres (`demo_file_blobs`) because a free web service has no disk.

The app reads `ConnectionStrings__Default`. If that is empty and `DEMO_MODE` is on, `DATABASE_URL` is used instead.
Sign-in uses the database; there is no JWT secret. `DEMO_ADMIN_EMAIL` and `DEMO_ADMIN_PASSWORD` are required the
first time the empty database is seeded. `DEMO_TECH_PASSWORD` and `DEMO_ENGINEER_PASSWORD` are optional.

Build and start are the Dockerfile: Node builds the web app, `dotnet publish` builds the API, and the container runs
`dotnet Torqd.Api.dll` on `http://0.0.0.0:10000`.

## Migrations
```bash
dotnet tool restore
cd server/Torqd.Api && dotnet ef migrations add <Name> -o Data/Migrations
```

## X: Drive sync
- One-way copy from the X: drive, run by `laptop/TORQD-XDrive-Sync.ps1` on a Windows computer that can see the drive. Download that file and keep it next to `config.txt`. The scan copies new files first, then compares files that are the same size as the app copy. The server refuses the same files, so an older copy of the script cannot upload them.
- Left out: pictures (jpg, jpeg, png, bmp, tif, tiff, gif, webp), CAD files, backup and batch files (.bak, .bat, .cmd, and the same kind of backup), packed archives (zip, rar, and the rest, including SENSEN Shock Development Pictures/Second Batch.zip), videos, and program files for now (.dll, .exe, and the Probe program's support files, including its driver files and its xml, json, and licence files). The whole CTW Automation folder, the whole Suspension Calculator folder, and the whole 3D Scans drawing folder are left out. LST-EQP-001 is kept as it is in the app and is not updated from the X: drive.
- Drawings: only a new PDF that is not already in the app. A changed drawing stays for a person to review. Nothing is renamed or renumbered. Fuel Pump PDFs whose names differ only by invisible U+200C characters after .pdf count as one copy, and the file that is kept keeps its name. Drawing files whose names are OLD copies are left out.
- File Room documents that are still copied keep the X: folder layout: pdf, xlsx, xls, docx, doc, pptx, and csv in the folders listed in the script's IncludeFolders setting. A new folder is created only when a file the sync copies is in that folder or in a folder under it. A folder already in the app is not renamed or deleted.
- Admin > X: Drive sync (`settings.manage`): a tick box that turns it on, a sync key that is shown once when it's made (only its hash is kept) and can be revoked, and the sync log (each run's counts, and the paths that need a look).
- The program checks paths in batches (`POST /api/xdrive/check`, size and time first, a hash only when the size matches) and sends only new or changed files (`POST /api/xdrive/upload` with the relative path, bytes, SHA-256 and last-modified time). A dry run changes nothing.
- File Room paths are found by folder name (ignoring case) from the top of the File Room, so `X:\Engineering\ISO Compliance Documents\...` lands in `ISO Compliance documents/...`. Drawing paths are found the same way in the drawing folders. Missing folders are made with the exact X: names; file names are never changed.
- A file already in the app at the same path is matched, never copied again. A changed file updates the same record: master files and Procedures save in place with no version change, other files get a new version. A changed drawing is never revised automatically; it is listed for a person to Revise. Fuel Pump drawings outside the ALL folder are left out, as in the drawings import.
- Nothing in the app is deleted when a file is removed from the X: drive, and a file removed or moved in the app isn't added back.
- Locked Validation and Development forms are never changed (a refused save is logged as locked). A new file under `06_Test_Data_Projects` also goes into Filled Forms, the same way the filled forms import did, and Validation and Development copies are locked when they are created.
- A copy changed in the app since the last sync, or one that's newer in the app than on the X: drive, is listed instead of overwritten.
- Every change is in the change history as "X: Drive sync".

