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

Drawing rules: one drawing per drawing number (TORQ'D keeps numbers unique; many part numbers may link to one drawing).
When the source holds several drawings with the same number (compared trimmed, upper case), one is kept:
  1. if any copies are linked to parts, only those are candidates; otherwise all copies are
  2. of the candidates, the one whose newest revision was uploaded most recently
  3. tie: the one linked to more parts, then the newest drawing update, then the lowest source Id
The other copies are not imported (their source rows and stored files are left alone). A number already used in
TORQ'D by a drawing that didn't come from this source is not imported either; it is reported.
Every drawing that comes over keeps with its number, title, revisions, file names and file references exactly as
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

def source_links():
    out = defaultdict(list)
    for l in rows(args.source_db, f'select "PartId", "DrawingId" from {S}.drawing_part_links'): out[l["DrawingId"]].append(l["PartId"])
    return out

def key_of(d): return number_of(d).strip().upper()

def keepers(ds, revs, dlinks):
    """Duplicate groups by number key and the kept drawing Id for every key (see the rule at the top)."""
    groups = defaultdict(list)
    for d in ds: groups[key_of(d)].append(d)
    keep = {}
    for k, g in groups.items():
        cand = [d for d in g if dlinks.get(d["Id"])] or g
        last = lambda d: max((r["CreatedAt"] for r in revs.get(d["Id"], [])), default="")
        cand = sorted(cand, key=lambda d: d["Id"])
        cand.sort(key=lambda d: (last(d), len(dlinks.get(d["Id"], [])), d["UpdatedAt"] or ""), reverse=True)
        keep[k] = cand[0]["Id"]
    return {k: g for k, g in groups.items() if len(g) > 1}, keep

def number_of(d):
    # The source keeps most drawing numbers in Title and leaves DrawingNumber empty; the number is taken as written.
    return d["DrawingNumber"] if (d["DrawingNumber"] or "").strip() else d["Title"]

# ---------- drawings ----------
if args.command == "drawings":
    ds, revs = source_drawings(); names = users()
    dups, keep = keepers(ds, revs, source_links()); kept = set(keep.values())
    have = {r["SourceId"] for r in rows(args.target_db, 'select "SourceId" from drawings where "SourceId" is not null')}
    other_keys = {r["NumberKey"] for r in rows(args.target_db, 'select "NumberKey" from drawings where "SourceId" is null')}
    extra_in_db = [d["Id"] for d in ds if d["Id"] in have and d["Id"] not in kept]
    problems = []
    for d in ds:
        if not revs.get(d["Id"]): problems.append((d, "no revision or file"))
        for r in revs.get(d["Id"], []):
            if len(r["StorageKey"]) > 80: problems.append((d, "storage key longer than TORQ'D keeps"))
        if len(number_of(d)) > 100: problems.append((d, "number longer than 100 characters"))
    for d in ds:
        if d["Id"] in kept and key_of(d) in other_keys: problems.append((d, "number already used by a TORQ'D drawing that isn't from this source"))
    bad = {d["Id"] for d, _ in problems}
    new = [d for d in ds if d["Id"] in kept and d["Id"] not in have and d["Id"] not in bad]
    nrev = sum(len(revs[d["Id"]]) for d in new)
    print(f"Source drawings: {len(ds)} ({sum(len(v) for v in revs.values())} revisions), already in TORQ'D: {len(have & {d['Id'] for d in ds})}, "
          f"to add: {len(new)} with {nrev} revisions, not addable: {len(bad)}")
    print(f"Numbers shared by more than one drawing in the source: {len(dups)} numbers, {sum(len(g) for g in dups.values())} drawings; "
          f"one kept per number, {sum(len(g) - 1 for g in dups.values())} extra copies not imported")
    print(f"Extra copies already in TORQ'D from an earlier run (their TORQ'D rows are removed on --apply; files untouched): {len(extra_in_db)}")
    print(f"Drawings whose number comes from Title (DrawingNumber empty in the source): {sum(1 for d in ds if not (d['DrawingNumber'] or '').strip())}")
    for d, why_ in problems[:20]: print("  not addable:", d["Title"], "-", why_)
    if not args.apply:
        print("Dry run. Nothing written. Add --apply to write."); sys.exit(0)
    if extra_in_db:
        ids = ",".join(f"'{i}'" for i in extra_in_db)
        psql(args.target_db, "-q", input=f"""BEGIN;
DELETE FROM drawings WHERE "SourceId" IN ({ids}) AND NOT EXISTS (SELECT 1 FROM part_drawing_links l WHERE l."DrawingId" = drawings."Id");
COMMIT;""")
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
    dlinks = source_links(); dups, keep = keepers(ds, revs, dlinks); kept = set(keep.values())
    pn = {p["Id"]: p["PartNumber"] for p in ps}
    # every source link points at the kept drawing of its number (same number, so nothing is guessed)
    links = defaultdict(dict); only_extra = set(); linked_drawings = set()
    for did, pids in dlinks.items():
        k = key_of(dmap[did])
        for pid in pids: links[pid][keep[k]] = dmap[keep[k]]; linked_drawings.add(keep[k])
    for pid in {pid for pids in dlinks.values() for pid in pids}:
        if not any(did in kept for did, pids in dlinks.items() if pid in pids): only_extra.add(pid)
    links = {pid: sorted(v.values(), key=lambda d: key_of(d)) for pid, v in links.items()}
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
            note = "Linked in the source only to a duplicate copy of this drawing number; shown with the kept drawing" if p["Id"] in only_extra else ""
            for d in dw: with_dwg.append([line, p["PartNumber"], number_of(d), upc, note])
        elif upc: no_dwg.append([p["PartNumber"], line, upc])
    key = lambda line, pn: (rank.get(line, 99), line, pn.upper())
    with_dwg.sort(key=lambda r: key(r[0], r[1])); no_dwg.sort(key=lambda r: key(r[1], r[0])); missing.sort(key=lambda r: key(r[1], r[0]))
    unlinked = []
    for d in ds:
        if d["Id"] in linked_drawings or d["Id"] not in kept: continue
        r = revs.get(d["Id"], [])[-1:] or [{"Revision": "", "FileName": ""}]
        unlinked.append([number_of(d), r[0]["Revision"], r[0]["FileName"], "", folder_path(d["FolderId"])])
    unlinked.sort(key=lambda r: r[0].upper())

    from zoneinfo import ZoneInfo
    def day(ts):
        if not ts: return ""
        t = datetime.datetime.fromisoformat(ts.replace(" ", "T"))
        if t.tzinfo is None: t = t.replace(tzinfo=datetime.timezone.utc)
        return t.astimezone(ZoneInfo("America/New_York")).strftime("%m/%d/%Y")
    duprows = []
    for k in sorted(dups):
        for d in sorted(dups[k], key=lambda d: (d["Id"] != keep[k], d["Id"])):
            r = revs.get(d["Id"], [])[-1:] or [{"Revision": "", "FileName": "", "CreatedAt": ""}]
            parts_ = sorted({pn[x] for x in dlinks.get(d["Id"], []) if x in pn}, key=str.upper)
            duprows.append([number_of(d), r[0]["Revision"], r[0]["FileName"], folder_path(d["FolderId"]), day(r[0]["CreatedAt"]), "; ".join(parts_), "Yes" if d["Id"] == keep[k] else "No"])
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
    sheet(t1, ["Product Line", "Part Number", "DWG Number", "UPC Code", "Note"], with_dwg, [20, 20, 30, 18, 60], ["B", "C", "D"])
    sheet(wb.create_sheet("Parts No Drawing"), ["Part Number", "Product Line", "UPC Code"], no_dwg, [20, 20, 18], ["A", "C"])
    sheet(wb.create_sheet("Drawings Not Linked"), ["DWG Number", "Rev", "File Name", "Product Line", "Folder"], unlinked, [30, 8, 34, 16, 60], ["A", "B"])
    sheet(wb.create_sheet("Missing UPC"), ["Part Number", "Product Line", "Has Drawing", "DWG Number"], missing, [20, 20, 12, 30], ["A", "D"])
    sheet(wb.create_sheet("Duplicate Drawings"), ["DWG Number", "Rev", "File Name", "Folder", "Upload Date", "Linked Part Numbers", "Kept"], duprows, [30, 8, 34, 50, 12, 60, 8], ["A", "B"])
    stamp = datetime.date.today().strftime("%Y-%m-%d")
    xl = os.path.join(args.out, f"TORQD-parts-review-{stamp}.xlsx"); wb.save(xl)
    mc = os.path.join(args.out, f"TORQD-parts-missing-UPC-{stamp}.csv")
    with open(mc, "w", newline="", encoding="utf-8-sig") as f:
        w = csv.writer(f); w.writerow(["Part Number", "Product Line", "Has Drawing", "DWG Number"]); w.writerows(missing)
    print(f"Wrote {xl} and {mc}")
    print(f"Duplicate groups {len(dups)}, drawings in them {len(duprows)}, kept {len(dups)}; parts whose only source link was a non-kept copy: {len(only_extra)} "
          f"(in scope and listed: {len({r[1] for r in with_dwg if r[4]})})")
    print(f"Tab 1 rows {len(with_dwg)} ({len({(r[0], r[1]) for r in with_dwg})} parts), tab 2 {len(no_dwg)}, tab 3 {len(unlinked)}, missing UPC {len(missing)}")
    for k in sorted(stats, key=lambda k: (rank.get(k, 99), k)): print(k, dict(stats[k]))
