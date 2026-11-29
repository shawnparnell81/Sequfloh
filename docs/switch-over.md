# Switch-over plan (Weeks 21–22): prepared locally, not run

Status on 11/29/2026: **prepared only.** Nothing has been deployed or pushed. Render, the live QualGuard IQ service,
its database and its R2 bucket were not touched. Every step below that changes something outside this repository
waits for Shawn's go.

## 1. Function parity check
- `tools/parity-check/parity_check.py` signs in and runs the actions from the Page's parity table against a **local**
  copy (it refuses any other address). It makes its own "Parity check …" records with fake data and removes them;
  a cancelled order with logged time can't be deleted by design, so one cancelled "Parity check … order" stays in the dev database per run.
- Latest result: `docs/parity-check.md` (also shown on **Admin › Switch-over**).
- Actions marked **screen** exist only in the browser (Print, Save as PDF, drag and drop, full-window views, scanning)
  and are checked by hand.
- The 9 actions that were **not built** were built on 11/29/2026 at Shawn's go (drawing folders and delete all, WI
  signatures, file share, archive and restore, report schedules, CSV and share, invites). Latest: 86 passed, 0 failed, 0 not built.

## 2. Readiness checks (Admin › Switch-over)
Live, read-only checks on the running copy: running mode, database schema, file storage (R2), public address,
ONLYOFFICE, Ask, active test accounts, and a real Admin. Secrets and connection strings are never shown, only whether
they're set. Record counts show what's in this database, to compare with the source counts after the data move.

## 3. What moves, from what (from the 11/26/2026 QualGuard backup, read locally)
Counts below are from `qg-backups-2026-11-26` (taken before that day's parts changes). The live counts differ since then
(the 8:48 AM parts were restored at 1:57 PM), so a **fresh read-only export is taken on switch-over day** and counted again.

| QualGuard IQ data | Rows in the 11/26 backup | Goes to TORQ'D | Open question |
| --- | --- | --- | --- |
| `parts` | 22,833 at 8:48 AM; 15,436 restored at 1:57 PM | Part Master (part number, description, drawing number, customer, notes) | Which column is the product line (`ProductFamily` or `ProductId`), and which other columns carry over: engineering, Monday |
| `drawings` + `drawing_revisions` | 17,899 + 17,899 | Drawings with their revision and status | Revision status mapping (Draft, Released, Superseded) |
| Drawing files in R2 (`drawingrevision/*`) | 17,563 files, 8.48 GB | Drawing revision files, exact names | See the storage note below |
| `record_links` (Drawing → Part) | 17,479 | Part–drawing links, as they are, never re-matched | None |
| `document_folders` + folder files | 3,153 folders (kind 0), 22,159 files | Files Explorer, exact names | None |
| Drawing folders (kind 1) | 11,865 | Not needed: drawings are listed by line and number | Confirm |
| Form templates | 158 | Forms › blank library, exact names | Kinds (general, validation, FAI) are set by Shawn after import |
| Work order template | 1 | Not moved: WO types are set in Admin | Confirm |
| Library backups | 38,688 rows, 17,550 files | Not moved (QualGuard's own backups; they stay in R2) | Confirm |

Sequfloh (work orders, time, chargebacks): the only local copy is a 11/03/2026 dump, too old to move. Its data needs a
fresh read-only export on switch-over day, and its mapping waits for the same Monday review.

**The importer isn't written yet.** It's the next step once the record layouts and header differences are settled with
engineering on Monday. It will run as a one-off against a copy first, with a dry run that shows the counts before it saves.

**Storage note ($0 rule).** The drawing files are 8.48 GB, and R2's free tier is 10 GB. The 11/26 backup copy in the same
bucket is another 8.48 GB. Copying the drawings again for TORQ'D would add 8.48 GB, so the importer should point TORQ'D
at the files already in R2 (read-only) rather than copy them. Check the bucket's current usage before switch-over day.

## 4. Switch-over day (each step waits for Shawn's go)
1. Announce a freeze: no changes in QualGuard IQ or Sequfloh during the move.
2. Fresh backups: QualGuard IQ database (`pg_dump`) and the R2 listing, read-only. Sequfloh database the same way.
3. Make an empty TORQ'D database on the existing Render Postgres (QualGuard's own database stays as it is, so going back is immediate).
4. Run the importer (dry run, check the counts against the backup, then save).
5. Point the existing Render web service at this repository's `Dockerfile` with the settings below, and deploy.
6. Sign in as Shawn, run the readiness page (everything green except the optional rows) and walk the parity list by hand.
7. Keep QualGuard IQ's last deploy available to roll back to for at least two weeks.

**Going back:** redeploy QualGuard IQ's last commit on the same service. Its database and R2 files were never changed.

## 5. Settings for the live service (set in the Render dashboard, never in the repository)
| Key | Value |
| --- | --- |
| `ASPNETCORE_ENVIRONMENT` | `Production` |
| `ConnectionStrings__Default` | The new TORQ'D database on the existing Render Postgres (internal address) |
| `Database__MigrateOnStart` | `true` |
| `Storage__Provider` | `S3` |
| `Storage__ServiceUrl`, `Storage__Bucket`, `Storage__AccessKeyId`, `Storage__SecretAccessKey` | R2, with a token limited to the TORQ'D bucket or prefix |
| `DocumentServer__AppUrl` | The address people open (qms-guard.com, later) |
| `DocumentServer__Url`, `DocumentServer__JwtSecret` | After the Oracle server exists (ONLYOFFICE, not before Monday) |
| `Assistant__ApiKey` | Optional; Ask stays off without it |
| `App__PublicUrl` | The address people open, used in invite and share links |
| `Email__Host`, `Email__Port`, `Email__UseSsl`, `Email__UserName`, `Email__Password`, `Email__From`, `Email__FromName` | Optional and free: the shop's own SMTP server. Without it invites give a link to copy and scheduled reports are saved on the report |

## 6. What's needed from Shawn
1. Optional: the shop's SMTP details (host, port, user, password, from address) if invites and scheduled reports should be emailed. Without them both still work: link to copy, report saved to download.
2. Monday with engineering: the record layouts and header differences, which QualGuard and Sequfloh columns move, and the product-line column.
3. A switch-over date and freeze window.
4. Approval, on that day, for the read-only exports and for each Render change in section 4.
5. An R2 token limited to TORQ'D's files, and a check of the bucket's current size.
6. Shawn's own Admin account details for the live service (made there; the test accounts never go to production).
7. ONLYOFFICE: the Oracle Always Free server (Monday). Ask: a free key, whenever wanted.
