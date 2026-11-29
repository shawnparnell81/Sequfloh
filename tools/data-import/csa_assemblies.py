"""
Combine Shawn's CSA workbooks into one sheet: one row per CSA assembly with its cross numbers and component part numbers.

  python3 tools/data-import/csa_assemblies.py --src "/path/CSA FILES" --out /path/TORQD-CSA-assemblies.xlsx

Sources (file names as Shawn keeps them):
  CSA Cross.xlsx                         the current cross list and UPC Code; its values always win
  CSA Cross - before duplicate cleanup   older copies: used only to fill a value CSA Cross leaves blank
  CSA Cross - before UPC merge
  CSA Spec Data.xlsx                     components (Strut Mount #, Spring Rest #, Coil Spring Number), top nut list,
                                         spring rest lists, strut mount list, and more crosses (fill only)
  Oreillys Part DMA.xlsx                 O'Reilly price file: the O'Reilly item number is the DMA number, so it adds no column

Values are written exactly as the source has them (as text). Blanks stay blank. "No" in Spring Rest # and #REF! cells
are not part numbers and are left blank. When two sources disagree, the higher one is kept and the difference is listed
on the Conflicts tab. For CSA only, the SENSEN # is the drawing number.
"""
import argparse, collections, os, re
import openpyxl

ap = argparse.ArgumentParser()
ap.add_argument("--src", required=True); ap.add_argument("--out", required=True)
a = ap.parse_args()

def sheet(f, name, hdr):
    wb = openpyxl.load_workbook(os.path.join(a.src, f), read_only=True, data_only=True)
    rs = list(wb[name].iter_rows(values_only=True))
    return [r for r in rs[hdr + 1:] if any(v not in (None, "") for v in r)]

skipped = collections.Counter()
def val(v, col=""):
    """The cell as Shawn wrote it, or None. Whole numbers stored by Excel as numbers come back without '.0'."""
    if v is None: return None
    if isinstance(v, float) and v.is_integer(): v = int(v)
    s = str(v)
    if s.strip() == "": return None
    if s.strip().upper() == "#REF!": skipped["#REF! cells"] += 1; return None
    return s
SENSEN = re.compile(r"^92\d\d-\d{4}$")
COLS = ["OREILLY PN", "NAPA PN", "NAPA CA PN", "NISSAN PN", "NAPA US PN", "DRAWING NUMBER (SENSEN #)", "TOP NUT PN", "SPRING PN",
        "SPRING SEAT PN", "SPRING REST PN", "TOP MOUNT PN", "UPC CODE"]
conflicts = []

# ---------- rows: one per assembly, in CSA Cross order ----------
CROSS = ["CSA Cross.xlsx", "CSA Cross - before duplicate cleanup.xlsx", "CSA Cross - before UPC merge.xlsx"]
cross = [sheet(f, "CSA Cross Data", 0) for f in CROSS]
rows, by_sen, by_or = [], {}, {}
for r in cross[0]:
    sen, orn = val(r[0]), val(r[1])
    if sen and sen in by_sen: row = by_sen[sen]
    elif not sen and orn and orn in by_or and not by_or[orn]["DRAWING NUMBER (SENSEN #)"]: row = by_or[orn]
    else:
        row = dict.fromkeys(COLS); rows.append(row)
        row["DRAWING NUMBER (SENSEN #)"] = sen
        if sen: by_sen[sen] = row
    for col, v in (("OREILLY PN", orn), ("NISSAN PN", val(r[2])), ("NAPA US PN", val(r[3])), ("NAPA CA PN", val(r[4])), ("UPC CODE", val(r[7]) if len(r) > 7 else None)):
        if v is None: continue
        if row[col] is None: row[col] = v
        elif row[col].strip() != v.strip(): conflicts.append(["CSA Cross.xlsx", "CSA Cross Data", sen or orn, col, row[col], v, "rows for the same SENSEN # disagree; first row kept"])
    if orn and orn not in by_or: by_or[orn] = row

def fill(row, col, v, src, key, note="kept the value already there"):
    if v is None or row is None: return
    if row[col] is None: row[col] = v; fills[(src, col)] += 1
    elif row[col].strip() != v.strip(): conflicts.append([src[0], src[1], key, col, row[col], v, note])
fills = collections.Counter()

spec = "CSA Spec Data.xlsx"

def find(sen, orn):
    return by_sen.get(sen) if sen else (by_or.get(orn) if orn else None)

# crosses from the older CSA Cross copies, then Spec Data (fill only)
for f, rs in zip(CROSS[1:], cross[1:]):
    for r in rs:
        sen, orn = val(r[0]), val(r[1]); row = find(sen, orn)
        for col, v in (("OREILLY PN", orn), ("NISSAN PN", val(r[2])), ("NAPA US PN", val(r[3])), ("NAPA CA PN", val(r[4])), ("UPC CODE", val(r[7]) if len(r) > 7 else None)):
            fill(row, col, v, (f, "CSA Cross Data"), sen or orn, "CSA Cross.xlsx value kept")
specrows = sheet(spec, "CSA Spec Data", 1)
for r in specrows:
    sen = val(r[0]); row = find(sen, None)
    for col, v in (("OREILLY PN", val(r[1])), ("NISSAN PN", val(r[2])), ("NAPA US PN", val(r[3])), ("NAPA CA PN", val(r[4]))):
        fill(row, col, v, (spec, "CSA Spec Data"), sen, "CSA Cross value kept")
for r in sheet(spec, "Cross", 0):
    sen = val(r[0]); row = find(sen, None)
    for col, v in (("OREILLY PN", val(r[1])), ("NISSAN PN", val(r[3])), ("NAPA CA PN", val(r[4])), ("NAPA US PN", val(r[5]))):
        fill(row, col, v, (spec, "Cross"), sen, "CSA Cross value kept")

# SENSEN # for rows that have only an O'Reilly number: taken only when Shawn's other lists give exactly one CSA number
cand = collections.defaultdict(set)
spec = "CSA Spec Data.xlsx"
for r in sheet(spec, "Updated OR Cross", 0): cand[val(r[1])].add(val(r[0]))
for r in sheet(spec, "Cross", 0): cand[val(r[1])].add(val(r[0]))
for r in sheet(spec, "Spring Rest List", 0): cand[val(r[1])].add(val(r[0]))
for r in sheet(spec, "Top Nut List", 0): cand[val(r[0])].add(val(r[1]))
sen_filled, sen_unclear, merged = 0, [], 0
for row in list(rows):
    if row["DRAWING NUMBER (SENSEN #)"] or not row["OREILLY PN"]: continue
    c = {x for x in cand.get(row["OREILLY PN"], set()) if x and SENSEN.match(x.strip())}
    if len(c) == 1:
        s = next(iter(c))
        if s in by_sen:
            other = by_sen[s]
            if other["OREILLY PN"] not in (None, row["OREILLY PN"]):
                sen_unclear.append((row["OREILLY PN"], s, f"that SENSEN # is already on O'Reilly {other['OREILLY PN']}")); continue
            # the same assembly listed twice in CSA Cross (once by SENSEN # without an O'Reilly number, once by O'Reilly number only)
            for col in COLS:
                if row[col] is None: continue
                if other[col] is None: other[col] = row[col]
                elif other[col].strip() != row[col].strip(): conflicts.append(["CSA Cross.xlsx", "CSA Cross Data", s, col, other[col], row[col], "same assembly listed by SENSEN # and by O'Reilly number; SENSEN row kept"])
            by_or[row["OREILLY PN"]] = other; rows.remove(row); merged += 1; continue
        row["DRAWING NUMBER (SENSEN #)"] = s; by_sen[s] = row; sen_filled += 1
    elif len(c) > 1: sen_unclear.append((row["OREILLY PN"], "; ".join(sorted(c)), "more than one SENSEN # listed"))


# ---------- components ----------
for r in specrows:
    sen = val(r[0]); row = find(sen, None)
    rest = val(r[24])
    if rest and rest.strip().lower() == "no": skipped["'No' in Spring Rest #"] += 1; rest = None
    fill(row, "TOP MOUNT PN", val(r[22]), (spec, "CSA Spec Data · Strut Mount #"), sen, "first row kept")
    fill(row, "SPRING REST PN", rest, (spec, "CSA Spec Data · Spring Rest #"), sen, "first row kept")
    fill(row, "SPRING PN", val(r[38]), (spec, "CSA Spec Data · Coil Spring Number"), sen, "first row kept")
for r in sheet(spec, "Top Nut List", 0):
    fill(find(val(r[1]), val(r[0])), "TOP NUT PN", val(r[2]), (spec, "Top Nut List"), val(r[1]) or val(r[0]), "first value kept")
for r in sheet(spec, "Spring Rest List", 0):
    fill(find(val(r[0]), val(r[1])), "SPRING REST PN", val(r[2]), (spec, "Spring Rest List"), val(r[0]) or val(r[1]), "CSA Spec Data value kept")
for r in sheet(spec, "Spring Rest and Bottom Bracket", 0):
    fill(find(val(r[0]), None), "SPRING REST PN", val(r[2]), (spec, "Spring Rest and Bottom Bracket"), val(r[0]), "CSA Spec Data value kept")
for r in sheet(spec, "Strut mount & bearing", 0):
    if (val(r[3]) or "").strip().lower() == "strut mount":
        fill(find(val(r[1]), None), "TOP MOUNT PN", val(r[2]), (spec, "Strut mount & bearing"), val(r[1]), "CSA Spec Data value kept")

# SPRING REST PN is left out when it is the same number as the spring seat (no source has a spring seat number today)
for row in rows:
    if row["SPRING REST PN"] and row["SPRING SEAT PN"] and row["SPRING REST PN"].strip() == row["SPRING SEAT PN"].strip(): row["SPRING REST PN"] = None

# no duplicate rows
out, seen = [], set()
for row in rows:
    t = tuple(row[c] for c in COLS)
    if t in seen: skipped["exact duplicate rows"] += 1; continue
    seen.add(t); out.append(row)
orn_count = collections.Counter(r["OREILLY PN"] for r in out if r["OREILLY PN"])
for k, n in orn_count.items():
    if n > 1: conflicts.append(["(combined)", "", k, "OREILLY PN", f"on {n} rows", "", "same O'Reilly number on more than one assembly"])

wb = openpyxl.Workbook(); wb.properties.creator = "Shawn Parnell"; wb.properties.lastModifiedBy = "Shawn Parnell"; wb.properties.title = "CSA assemblies"
ws = wb.active; ws.title = "CSA Assemblies"; ws.append(COLS)
from openpyxl.styles import Font
for c in ws[1]: c.font = Font(bold=True)
for row in out: ws.append([row[c] for c in COLS])
for col in ws.iter_cols(min_row=2):
    for c in col: c.number_format = "@"
for i, w in enumerate([14, 12, 14, 18, 22, 24, 14, 12, 15, 15, 14, 16], 1): ws.column_dimensions[openpyxl.utils.get_column_letter(i)].width = w
ws.freeze_panes = "A2"; ws.auto_filter.ref = ws.dimensions
cs = wb.create_sheet("Conflicts"); cs.append(["File", "Sheet / column", "SENSEN # or O'Reilly PN", "Column", "Value kept", "Other value", "Note"])
for c in cs[1]: c.font = Font(bold=True)
for c in conflicts: cs.append(c)
for c in sen_unclear: cs.append(["CSA Spec Data.xlsx", "OR to SENSEN lists", c[0], "DRAWING NUMBER (SENSEN #)", "", c[1], "left blank: " + c[2]])
os.makedirs(os.path.dirname(a.out), exist_ok=True); wb.save(a.out)

print("rows", len(out))
for c in COLS: print(f"  {c}: {sum(1 for r in out if r[c])}")
print("SENSEN # filled from the OR lists:", sen_filled, "| O'Reilly-only rows merged into their SENSEN row:", merged, "| left blank as unclear:", len(sen_unclear))
print("filled from lower sources:", dict(fills))
print("conflicts:", len(conflicts), collections.Counter((c[0], c[1], c[3]) for c in conflicts).most_common())
print("skipped:", dict(skipped))
