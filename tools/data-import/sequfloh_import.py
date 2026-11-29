"""
TORQ'D data import from a Sequfloh/QualGuard database copy (the 11/03/2026 dump today; a fresh export at switch-over).

Runs only against LOCAL databases. It reads the source copy, never changes it, and never prints secrets
(user rows are read as Id and display name only).

  # restore a dump into a scratch source database (dropped and made again each time)
  python3 tools/data-import/sequfloh_import.py --dump /path/sequfloh-db.dump restore
  # drawings: dry run shows the counts; --apply writes them into TORQ'D
  python3 tools/data-import/sequfloh_import.py drawings [--apply]
  # parts: the review workbook only. Parts are NOT imported (on hold until Shawn decides).
  python3 tools/data-import/sequfloh_import.py parts-review --out /workspace/torqd-exports

Drawing rules: every drawing comes over with its number, title, revisions, file names and file references exactly as
they are in the source. Files are not copied: each revision keeps the source storage key, so TORQ'D reads the files
already in storage. No part links are made. Running it again adds only drawings it hasn't brought over before.

Parts rules (Shawn, 11/29/2026), used by parts-review and kept for the import later:
  - product lines, exactly as the source names them: CSA, Shocks, Fuel Pump, Fuel Injector, BWS, Lift Support (gas
    and electric), Bulldog HD Shocks, HD Shocks, Air Suspension; plus every Nissan part number in any line
  - only parts with a drawing linked in the source, except Bulldog HD Shocks, HD Shocks and Air Suspension, which
    come over with or without one
  - each part carries its UPC from the source; a part without one is listed as missing and held, never made up
  - only the drawing links that already exist in the source; nothing is matched or guessed
"""
import argparse, csv, datetime, io, os, re, subprocess, sys, tempfile, uuid
from collections import Counter, defaultdict

# ---------- rules ----------
LINES = ["CSA", "Shocks", "Fuel Pump", "Fuel Injector", "BWS", "Lift Support", "Bulldog HD Shocks", "HD Shocks", "Air Suspension"]
NO_DRAWING_NEEDED = {"Bulldog HD Shocks", "HD Shocks", "Air Suspension"}
# Nissan parts are the ones the source files under a Nissan group in the part's category path,
# e.g. "Shock : Nissan Shocks", "Lift Supports : Std Lift Support : Nissan Std Lift Support".
NISSAN = re.compile(r"(^|:)\s*Nissan\b", re.I)

def is_nissan(p): return bool(NISSAN.search(p["Description"] or ""))
def in_scope(p): return p["ProductFamily"] in LINES or is_nissan(p)

# ---------- local databases only ----------
ap = argparse.ArgumentParser()
ap.add_argument("command", choices=["restore", "drawings", "parts-review", "parts"])
ap.add_argument("--dump", help="pg_dump -Fc file of the source (restore only)")
ap.add_argument("--host", default="localhost"); ap.add_argument("--port", default="5544"); ap.add_argument("--user", default="torqd")
ap.add_argument("--source-db", default="src_sequfloh_1103"); ap.add_argument("--schema", default="sqf")
ap.add_argument("--target-db", default="torqd_dev")
ap.add_argument("--apply", action="store_true", help="write the drawings (otherwise a dry run)")
ap.add_argument("--out", default="/workspace/torqd-exports")
args = ap.parse_args()
if args.host not in ("localhost", "127.0.0.1"):
    sys.exit("Refusing to run: this import only reads and writes local databases.")
S = args.schema

def psql(db, *a, input=None):
    r = subprocess.run(["psql", "-h", args.host, "-p", args.port, "-U", args.user, "-d", db, "-v", "ON_ERROR_STOP=1", *a],
                       capture_output=True, text=True, input=input)
    if r.returncode != 0: sys.exit(f"psql failed on {db}: {r.stderr.strip()[:400]}")
    return r.stdout

def rows(db, sql):
    out = psql(db, "-c", f"\\copy ({sql}) to stdout with csv header")
    return list(csv.DictReader(io.StringIO(out)))

if args.command == "restore":
    if not args.dump or not os.path.exists(args.dump): sys.exit("Give --dump with the source dump file.")
    if args.source_db in (args.target_db, "torqd_dev", "torqd_test"): sys.exit("The source copy needs its own scratch database.")
    psql("postgres", "-c", f'DROP DATABASE IF EXISTS "{args.source_db}"'); psql("postgres", "-c", f'CREATE DATABASE "{args.source_db}"')
    r = subprocess.run(["pg_restore", "-h", args.host, "-p", args.port, "-U", args.user, "-d", args.source_db, "--no-owner", "--no-acl", args.dump], capture_output=True, text=True)
    if r.returncode != 0: sys.exit(f"pg_restore failed: {r.stderr.strip()[:400]}")
    print(f"Restored {os.path.basename(args.dump)} into {args.source_db}.")
    sys.exit(0)

def users():  # display names only
    return {u["Id"]: u["DisplayName"] for u in rows(args.source_db, f'select "Id", "DisplayName" from {S}.users')}

def source_drawings():
    ds = rows(args.source_db, f'select "Id", "FolderId", "Title", "DrawingNumber", "IsArchived", "CreatedAt", "CreatedById", "UpdatedAt", "UpdatedById" from {S}.drawings')
    rv = rows(args.source_db, f'select "Id", "DrawingId", "Revision", "FileName", "ContentType", "StorageKey", "SizeBytes", "Notes", "CreatedByName", "CreatedAt" from {S}.drawing_revisions')
    by = defaultdict(list)
    for r in rv: by[r["DrawingId"]].append(r)
    for v in by.values(): v.sort(key=lambda r: (r["CreatedAt"], r["Id"]))
    return ds, by

def number_of(d):
    # The source keeps most drawing numbers in Title and leaves DrawingNumber empty; the number is taken as written.
    return d["DrawingNumber"] if (d["DrawingNumber"] or "").strip() else d["Title"]

# ---------- drawings ----------
if args.command == "drawings":
    ds, revs = source_drawings(); names = users()
    have = {r["SourceId"] for r in rows(args.target_db, 'select "SourceId" from drawings where "SourceId" is not null')}
    problems = []
    for d in ds:
        if not revs.get(d["Id"]): problems.append((d, "no revision or file"))
        for r in revs.get(d["Id"], []):
            if len(r["StorageKey"]) > 80: problems.append((d, "storage key longer than TORQ'D keeps"))
        if len(number_of(d)) > 100: problems.append((d, "number longer than 100 characters"))
    bad = {d["Id"] for d, _ in problems}
    new = [d for d in ds if d["Id"] not in have and d["Id"] not in bad]
    keys = Counter(number_of(d).strip().upper() for d in ds)
    nrev = sum(len(revs[d["Id"]]) for d in new)
    print(f"Source drawings: {len(ds)} ({sum(len(v) for v in revs.values())} revisions), already in TORQ'D: {len(have & {d['Id'] for d in ds})}, "
          f"to add: {len(new)} with {nrev} revisions, not addable: {len(bad)}")
    print(f"Numbers shared by more than one drawing in the source: {sum(1 for v in keys.values() if v > 1)} numbers, {sum(v for v in keys.values() if v > 1)} drawings (kept as separate drawings)")
    print(f"Drawings whose number comes from Title (DrawingNumber empty in the source): {sum(1 for d in ds if not (d['DrawingNumber'] or '').strip())}")
    for d, why_ in problems[:20]: print("  not addable:", d["Title"], "-", why_)
    if not args.apply:
        print("Dry run. Nothing written. Add --apply to write."); sys.exit(0)
    tmp = tempfile.mkdtemp()
    dpath, rpath = os.path.join(tmp, "d.csv"), os.path.join(tmp, "r.csv")
    with open(dpath, "w", newline="") as f:
        w = csv.writer(f)
        for d in new:
            n = number_of(d)
            w.writerow([str(uuid.uuid4()), n, n.strip().upper(), d["Title"], d["Id"], d["CreatedAt"], names.get(d["CreatedById"], ""), d["UpdatedAt"], names.get(d["UpdatedById"], "")])
    with open(rpath, "w", newline="") as f:
        w = csv.writer(f)
        for d in new:
            for i, r in enumerate(revs[d["Id"]], 1):
                w.writerow([str(uuid.uuid4()), d["Id"], i, r["Revision"], r["FileName"], r["StorageKey"], r["ContentType"], r["SizeBytes"], r["Notes"], r["CreatedAt"], r["CreatedByName"], r["Id"]])
    sql = f"""
BEGIN;
CREATE TEMP TABLE sd (id uuid, num text, k text, title text, src uuid, ca timestamptz, cb text, ua timestamptz, ub text);
CREATE TEMP TABLE sr (id uuid, dsrc uuid, seq int, rev text, fname text, skey text, ctype text, size bigint, note text, ca timestamptz, cb text, src uuid);
\\copy sd from '{dpath}' with csv
\\copy sr from '{rpath}' with csv
INSERT INTO drawings ("Id","DrawingNumber","NumberKey","Title","ProductLineId","FolderId","SourceId","CreatedAt","CreatedByName","UpdatedAt","UpdatedByName")
  SELECT id, num, k, title, NULL, NULL, src, ca, NULLIF(cb,''), ua, NULLIF(ub,'') FROM sd WHERE NOT EXISTS (SELECT 1 FROM drawings x WHERE x."SourceId" = sd.src);
INSERT INTO drawing_revisions ("Id","DrawingId","Seq","Revision","Status","FileName","StorageKey","ContentType","Size","Note","CreatedAt","CreatedByName","SourceId")
  SELECT sr.id, d."Id", sr.seq, sr.rev, '', sr.fname, sr.skey, sr.ctype, sr.size, NULLIF(sr.note,''), sr.ca, NULLIF(sr.cb,''), sr.src
  FROM sr JOIN drawings d ON d."SourceId" = sr.dsrc WHERE NOT EXISTS (SELECT 1 FROM drawing_revisions x WHERE x."SourceId" = sr.src);
COMMIT;
"""
    psql(args.target_db, "-q", input=sql)
    got = rows(args.target_db, 'select count(*) d, (select count(*) from drawing_revisions where "SourceId" is not null) r from drawings where "SourceId" is not null')[0]
    print(f"Written. TORQ'D now has {got['d']} imported drawings with {got['r']} revisions. Part links made: 0.")
    sys.exit(0)

# ---------- parts ----------
if args.command == "parts":
    sys.exit("Parts are on hold: Shawn hasn't approved moving parts yet. Use parts-review for the review workbook.")

if args.command == "parts-review":
    from openpyxl import Workbook
    from openpyxl.styles import Font
    from openpyxl.utils import get_column_letter
    ps = rows(args.source_db, f'select "Id", "PartNumber", "ProductFamily", "Description", "Upc" from {S}.parts')
    ds, revs = source_drawings(); dmap = {d["Id"]: d for d in ds}
    folders = {f["Id"]: f for f in rows(args.source_db, f'select "Id", "Name", "ParentId" from {S}.drawing_folders')}
    def folder_path(fid):
        parts, seen = [], set()
        while fid and fid in folders and fid not in seen:
            seen.add(fid); parts.append(folders[fid]["Name"]); fid = folders[fid]["ParentId"]
        return " / ".join(reversed(parts))
    links = defaultdict(list); linked_drawings = set()
    for l in rows(args.source_db, f'select "PartId", "DrawingId" from {S}.drawing_part_links'):
        links[l["PartId"]].append(dmap[l["DrawingId"]]); linked_drawings.add(l["DrawingId"])
    for v in links.values(): v.sort(key=lambda d: number_of(d).upper())
    rank = {k: i for i, k in enumerate(LINES)}
    stats = defaultdict(Counter); with_dwg, no_dwg, missing = [], [], []
    for p in ps:
        if not in_scope(p): continue
        line = p["ProductFamily"]; dw = links.get(p["Id"], []); upc = (p["Upc"] or "").strip()
        s = stats[line]; s["in scope"] += 1; s["Nissan"] += is_nissan(p)
        if dw: s["with drawing"] += 1
        elif line in NO_DRAWING_NEEDED: s["no drawing, line allowed"] += 1
        else: s["left out: no drawing"] += 1; continue
        if upc: s["with UPC"] += 1
        else: s["missing UPC"] += 1; missing.append([p["PartNumber"], line, "Yes" if dw else "No", "; ".join(number_of(d) for d in dw)])
        if dw:
            for d in dw: with_dwg.append([line, p["PartNumber"], number_of(d), upc])
        elif upc: no_dwg.append([p["PartNumber"], line, upc])
    key = lambda line, pn: (rank.get(line, 99), line, pn.upper())
    with_dwg.sort(key=lambda r: key(r[0], r[1])); no_dwg.sort(key=lambda r: key(r[1], r[0])); missing.sort(key=lambda r: key(r[1], r[0]))
    unlinked = []
    for d in ds:
        if d["Id"] in linked_drawings: continue
        r = revs.get(d["Id"], [])[-1:] or [{"Revision": "", "FileName": ""}]
        unlinked.append([number_of(d), r[0]["Revision"], r[0]["FileName"], "", folder_path(d["FolderId"])])
    unlinked.sort(key=lambda r: r[0].upper())

    os.makedirs(args.out, exist_ok=True)
    wb = Workbook(); wb.properties.creator = "Shawn Parnell"; wb.properties.lastModifiedBy = "Shawn Parnell"; wb.properties.title = "TORQ'D parts review"
    bold = Font(bold=True)
    def sheet(ws, head, data, widths, text_cols):
        ws.append(head)
        for c in ws[1]: c.font = bold
        for r in data: ws.append(r)
        for col in text_cols:
            for c in ws[col][1:]: c.number_format = "@"
        ws.freeze_panes = "A2"; ws.auto_filter.ref = ws.dimensions
        for i, w in enumerate(widths, 1): ws.column_dimensions[get_column_letter(i)].width = w
    t1 = wb.active; t1.title = "Parts with Drawings"
    sheet(t1, ["Product Line", "Part Number", "DWG Number", "UPC Code"], with_dwg, [20, 20, 30, 18], ["B", "C", "D"])
    sheet(wb.create_sheet("Parts No Drawing"), ["Part Number", "Product Line", "UPC Code"], no_dwg, [20, 20, 18], ["A", "C"])
    sheet(wb.create_sheet("Drawings Not Linked"), ["DWG Number", "Rev", "File Name", "Product Line", "Folder"], unlinked, [30, 8, 34, 16, 60], ["A", "B"])
    sheet(wb.create_sheet("Missing UPC"), ["Part Number", "Product Line", "Has Drawing", "DWG Number"], missing, [20, 20, 12, 30], ["A", "D"])
    stamp = datetime.date.today().strftime("%Y-%m-%d")
    xl = os.path.join(args.out, f"TORQD-parts-review-{stamp}.xlsx"); wb.save(xl)
    mc = os.path.join(args.out, f"TORQD-parts-missing-UPC-{stamp}.csv")
    with open(mc, "w", newline="", encoding="utf-8-sig") as f:
        w = csv.writer(f); w.writerow(["Part Number", "Product Line", "Has Drawing", "DWG Number"]); w.writerows(missing)
    print(f"Wrote {xl} and {mc}")
    print(f"Tab 1 rows {len(with_dwg)} ({len({(r[0], r[1]) for r in with_dwg})} parts), tab 2 {len(no_dwg)}, tab 3 {len(unlinked)}, missing UPC {len(missing)}")
    for k in sorted(stats, key=lambda k: (rank.get(k, 99), k)): print(k, dict(stats[k]))
