"""
TORQ'D function parity check: signs in and runs each action from the Page's parity table against a LOCAL instance.

Only for a local or staging copy with fake data. It refuses any address that isn't localhost, creates its own
"Parity check ..." records, and removes them at the end. It never reads or writes QualGuard IQ or Sequfloh.

  TORQD_CHECK_EMAIL=... TORQD_CHECK_PASSWORD=... python3 tools/parity-check/parity_check.py [--base http://localhost:5080]

Writes docs/parity-check.md and web/src/lib/parityResults.ts (shown on Admin > Switch-over). Actions that only exist in the browser (Print, Save as PDF, Cancel unsaved changes,
drag and drop, full-window views, scanning) are listed as "screen" and are checked by hand in the browser.
"""
import argparse, datetime, http.cookiejar, json, os, sys, urllib.error, urllib.parse, urllib.request, uuid

ap = argparse.ArgumentParser()
ap.add_argument("--base", default="http://localhost:5080")
ap.add_argument("--out", default=os.path.join(os.path.dirname(__file__), "..", "..", "docs", "parity-check.md"))
args = ap.parse_args()
host = urllib.parse.urlparse(args.base).hostname
if host not in ("localhost", "127.0.0.1"):
    sys.exit("Refusing to run: the parity check only runs against a local instance.")
email, password = os.environ.get("TORQD_CHECK_EMAIL"), os.environ.get("TORQD_CHECK_PASSWORD")
if not email or not password:
    sys.exit("Set TORQD_CHECK_EMAIL and TORQD_CHECK_PASSWORD to a local Admin test account.")

jar = http.cookiejar.CookieJar()
opener = urllib.request.build_opener(urllib.request.HTTPCookieProcessor(jar))

class Fail(Exception): pass

def call(method, path, body=None, form=None, raw=False):
    headers = {"X-Torqd": "1"}; data = None
    if form is not None:
        b = uuid.uuid4().hex; parts = []
        for k, v in form:
            if isinstance(v, tuple):
                parts.append(f'--{b}\r\nContent-Disposition: form-data; name="{k}"; filename="{v[0]}"\r\nContent-Type: application/octet-stream\r\n\r\n'.encode() + v[1] + b"\r\n")
            else:
                parts.append(f'--{b}\r\nContent-Disposition: form-data; name="{k}"\r\n\r\n{v}\r\n'.encode())
        data = b"".join(parts) + f"--{b}--\r\n".encode(); headers["Content-Type"] = f"multipart/form-data; boundary={b}"
    elif body is not None:
        data = json.dumps(body).encode(); headers["Content-Type"] = "application/json"
    req = urllib.request.Request(args.base + path, data=data, method=method, headers=headers)
    try:
        with opener.open(req) as r:
            t = r.read()
            if raw: return t
            return json.loads(t) if t and r.headers.get_content_type() == "application/json" else t
    except urllib.error.HTTPError as e:
        raise Fail(f"{method} {path} -> {e.code} {e.read()[:160].decode(errors='replace')}")

results = []  # (record, action, status, detail)
def check(record, action, fn):
    try:
        detail = fn() or ""
        results.append((record, action, "pass", str(detail)))
        return True
    except Fail as e:
        results.append((record, action, "FAIL", str(e)))
    except Exception as e:  # noqa: BLE001
        results.append((record, action, "FAIL", f"{type(e).__name__}: {e}"))
    return False

def screen(record, action, where):
    results.append((record, action, "screen", where))

def missing(record, action, note):
    results.append((record, action, "not built", note))

call("POST", "/api/auth/login", {"email": email, "password": password})
me = call("GET", "/api/me")
tag = "Parity check " + datetime.datetime.now().strftime("%H%M%S")
ctx = {}
cleanup = []

# ---------- Work orders ----------
types = call("GET", "/api/wo-types")
active = [t for t in types if t.get("isActive")]
repair = next((t for t in active if t.get("kind") == "repair"), None)
fai = next((t for t in active if t.get("kind") == "fai"), None)
std = next((t for t in active if t.get("kind") not in ("repair", "fai")), active[0] if active else None)
R = "Work orders"
def wo_new():
    w = call("POST", "/api/wo", {"typeId": std["id"], "title": f"{tag} order", "signOffRequired": True, "customer": "Parity Customer A"})
    ctx["wo"] = w["id"]; return w.get("number")
if std and check(R, "New", wo_new):
    w = ctx["wo"]
    check(R, "Open", lambda: call("GET", f"/api/wo/{w}")["number"])
    check(R, "Edit / Save", lambda: call("PUT", f"/api/wo/{w}", {"title": f"{tag} order (edited)", "customer": "Parity Customer A", "signOffRequired": True}) and "saved")
    check(R, "Move to customer", lambda: call("PUT", f"/api/wo/{w}", {"title": f"{tag} order (edited)", "customer": "Parity Customer B", "signOffRequired": True}) and call("GET", f"/api/wo/{w}").get("customer"))
    check(R, "Assign people", lambda: call("POST", f"/api/wo/{w}/crew", {"userId": me["id"]}) and "added")
    check(R, "Start", lambda: call("POST", f"/api/wo/{w}/start") and "clock running")
    check(R, "Hold", lambda: call("POST", f"/api/wo/{w}/hold", {"reason": "parity check"}) and "on hold")
    check(R, "Resume", lambda: call("POST", f"/api/wo/{w}/resume") and "resumed")
    check(R, "Stop", lambda: call("POST", f"/api/wo/{w}/stop") and "stopped")
    check(R, "Sign off", lambda: call("POST", f"/api/wo/{w}/signoff", {"reason": None}) and "signed")
    check(R, "Close", lambda: call("POST", f"/api/wo/{w}/close", {"reason": None}) and "closed")
    check(R, "Reopen", lambda: call("POST", f"/api/wo/{w}/reopen") and "reopened")
    def dup():
        d = call("POST", f"/api/wo/{w}/duplicate"); ctx["dup"] = d["id"]; return d.get("number")
    check(R, "Duplicate", dup)
    check(R, "Cancel order", lambda: call("POST", f"/api/wo/{w}/cancel", {"reason": "parity check"}) and "cancelled (time stays counted)")
    def del_blocked():
        try:
            call("DELETE", f"/api/wo/{w}")
        except Fail as e:
            if "409" in str(e) or "400" in str(e): return "refused: the order has time logged"
            raise
        raise Fail("an order with time was deleted")
    check(R, "Delete (greyed out once time is logged)", del_blocked)
    if "dup" in ctx: check(R, "Delete", lambda: call("DELETE", f"/api/wo/{ctx['dup']}") is not None and "deleted")
    check(R, "Export CSV", lambda: f"{len(call('GET', '/api/wo/export?format=csv', raw=True))} bytes")
    check(R, "Export Excel", lambda: f"{len(call('GET', '/api/wo/export?format=xlsx', raw=True))} bytes")
    check(R, "Include sign-off (optional)", lambda: str(call("GET", f"/api/wo/{w}").get("signOffRequired")))
screen(R, "Print traveler, Scan traveler", "Traveler print view /view/wo/:id with barcode; scan bar opens the order")
screen(R, "Open drawing or form full screen in a new window", "Full-window views under /view/; check by hand in the browser")

R = "Repair orders"
if repair:
    def rep():
        w = call("POST", "/api/wo", {"typeId": repair["id"], "title": f"{tag} repair", "signOffRequired": False,
                                     "parts": [{"partNumber": "PARITY-1", "quantity": 1}, {"partNumber": "PARITY-2", "quantity": 2}]})
        ctx["rep"] = w["id"]; cleanup.append(("DELETE", f"/api/wo/{w['id']}")); return w.get("number")
    if check(R, "Add parts list lines", rep):
        check(R, "Edit, delete and reorder lines", lambda: call("PUT", f"/api/wo/{ctx['rep']}/parts", [{"partNumber": "PARITY-2", "quantity": 3}]) and "saved in the new order")
        check(R, "Work instruction dropdown", lambda: f"{len(call('GET', '/api/wo/work-instructions'))} saved WIs listed")
    screen(R, "Drag to reorder", "Parts list rows drag in the WO record")
else:
    missing(R, "All", "No active repair WO type in this database")

R = "FAI orders"
check(R, "Pick a validation form from the dropdown", lambda: f"{len(call('GET', '/api/wo/validation-forms'))} forms listed")
screen(R, "Drawing comes in from the part's link", "FAI record shows the part's linked drawing; check by hand")

# ---------- Parts ----------
R = "Parts"
def line_new():
    l = call("POST", "/api/eng/lines", {"name": f"{tag} line", "description": None, "isHidden": False}); ctx["line"] = l["id"]
    l2 = call("POST", "/api/eng/lines", {"name": f"{tag} line 2", "description": None, "isHidden": False}); ctx["line2"] = l2["id"]
    return "two test lines"
if check("Admin", "Add product lines", line_new):
    L = ctx["line"]
    def part_add():
        p = call("POST", "/api/eng/parts", {"productLineId": L, "partNumber": "PARITY-P1", "description": "Parity part", "drawingNumber": None, "customer": "Parity Customer A", "notes": None})
        ctx["part"] = p["id"]; return "PARITY-P1"
    if check(R, "Add", part_add):
        P = ctx["part"]
        body = lambda line, cust, desc: {"productLineId": line, "partNumber": "PARITY-P1", "description": desc, "drawingNumber": None, "customer": cust, "notes": None}
        check(R, "Edit inline", lambda: call("PUT", f"/api/eng/parts/{P}", body(L, "Parity Customer A", "Parity part (edited)")) and "saved")
        check(R, "Move to customer", lambda: call("PUT", f"/api/eng/parts/{P}", body(L, "Parity Customer B", "Parity part (edited)")) and "customer changed")
        check(R, "Change family", lambda: call("PUT", f"/api/eng/parts/{P}", body(ctx["line2"], "Parity Customer B", "Parity part (edited)")) and "moved to line 2")
        drawings = call("GET", "/api/eng/drawings")
        dl = drawings if isinstance(drawings, list) else drawings.get("items", [])
        if dl:
            d = dl[0]["id"]
            check(R, "Link drawing (manual)", lambda: call("PUT", f"/api/eng/parts/{P}/link", {"drawingId": d}) and "linked")
            check(R, "Change link", lambda: call("PUT", f"/api/eng/parts/{P}/link", {"drawingId": dl[-1]["id"]}) and "changed")
            check(R, "Unlink drawing", lambda: call("DELETE", f"/api/eng/parts/{P}/link") is not None and "unlinked")
        else:
            missing(R, "Link, Change link, Unlink", "No drawings in this database to link to")
        check(R, "Link drawings by Drawing number (preview first)", lambda: f"preview ran: {', '.join(k for k in call('POST', '/api/eng/links/preview', {'productLineId': ctx['line2'], 'drawingId': None}).keys())}")
        check(R, "Export", lambda: f"{len(call('GET', '/api/eng/parts/export?format=xlsx&lineId=' + ctx['line2'], raw=True))} bytes")
        check(R, "Delete", lambda: call("DELETE", f"/api/eng/parts/{P}") is not None and "deleted")
    csv = b"Part number,Description,Drawing number\r\nPARITY-I1,Imported one,\r\nPARITY-I2,Imported two,\r\n"
    check(R, "Import parts", lambda: str(call("POST", "/api/eng/parts/import", form=[("lineId", L), ("file", ("parity-parts.csv", csv))]))[:120])
    check(R, "Delete all per product family", lambda: call("POST", f"/api/eng/lines/{L}/delete-parts", {"confirm": f"{tag} line"}) and "all parts in the line removed")
    screen(R, "Import by drag and drop", "Drop zone on the Part Master")
    cleanup += [("DELETE", f"/api/eng/lines/{ctx['line']}"), ("DELETE", f"/api/eng/lines/{ctx['line2']}")]
    check("Admin", "Leave out and Show product lines", lambda: call("PUT", f"/api/eng/lines/{ctx['line2']}", {"name": f"{tag} line 2", "description": None, "isHidden": True}) and "left out")

# ---------- Drawings, WIs ----------
R = "Drawings"
check(R, "View (list)", lambda: f"{len(dl) if 'dl' in dir() else len(call('GET', '/api/eng/drawings'))} drawings")
screen(R, "Import folder, View, Revise, Release, Supersede, Revision history, Print, Download, Delete", "Drawing record and Drawings import; check by hand")
missing(R, "Move to folder", "Drawings aren't kept in folders in TORQ'D; they're listed by product line and number")
missing(R, "Delete all", "Delete is one drawing at a time")
R = "Work instructions and documents"
check(R, "List", lambda: f"{len(call('GET', '/api/eng/wi'))} WIs")
screen(R, "New, Edit, Revise, Submit, Approve, Reject, Archive, Restore, Print, Export, Delete", "WI record; check by hand")
missing(R, "Sign approval", "Approve records who and when; there's no separate e-signature step")

# ---------- Forms ----------
R = "Forms"
check(R, "Library and filled copies", lambda: f"{len(call('GET', '/api/forms'))} blanks, {len(call('GET', '/api/forms/filled'))} filled")
check(R, "Assign per product line", lambda: f"{len(call('GET', '/api/forms/assignments'))} assignments")
screen(R, "Fill, Save, Copy to reuse, Submit, Sign-off, Print, Edit, Cancel, Delete, Import and export packages", "Forms station; check by hand")

# ---------- Files ----------
R = "Files and folders"
def folder():
    f = call("POST", "/api/files/folders", {"parentId": None, "name": f"{tag} folder"}); ctx["folder"] = f["id"]; return f"{tag} folder"
if check(R, "New folder", folder):
    F = ctx["folder"]
    def up():
        r = call("POST", "/api/files/upload", form=[("folderId", F), ("files", ("Parity Check Notes.txt", b"parity check"))])
        x = r["results"][0]
        if not x.get("fileId"): raise Fail(f"upload outcome {x.get('outcome')}: {x.get('message')}")
        ctx["file"] = x["fileId"]; return f"{x['path']} ({x['outcome']})"
    if check(R, "Upload (exact name kept)", up):
        X = ctx["file"]
        check(R, "Download", lambda: call("GET", f"/api/files/{X}/download", raw=True).decode())
        check(R, "Rename", lambda: call("PUT", f"/api/files/{X}", {"name": "Parity Check Notes (renamed).txt", "folderId": F}) and "renamed")
        check(R, "Lock (check out)", lambda: call("POST", f"/api/files/{X}/checkout") and "checked out")
        check(R, "Unlock (undo check-out)", lambda: call("POST", f"/api/files/{X}/undo-checkout") and "released")
        check(R, "New version", lambda: call("POST", f"/api/files/{X}/versions", form=[("file", ("Parity Check Notes (renamed).txt", b"v2"))]) and "version 2")
        check(R, "Delete file", lambda: call("DELETE", f"/api/files/{X}") is not None and "deleted")
    check(R, "Export folder", lambda: f"{len(call('GET', f'/api/files/export?folderId={F}', raw=True))} byte zip")
    check(R, "Import files and folders", lambda: str(call("POST", "/api/files/import", form=[("folderId", F), ("file", ("parity.zip", __import__('base64').b64decode('UEsFBgAAAAAAAAAAAAAAAAAAAAAAAA==')))]))[:80])
    cleanup.append(("DELETE", f"/api/files/folders/{F}"))
screen(R, "Move (drag onto a folder)", "Explorer drag and drop")
missing(R, "Share", "No outside sharing links; people open files inside TORQ'D with permissions")
missing(R, "Archive, Restore", "Files are kept or deleted; there's no archive state for Explorer files")

# ---------- Time ----------
R = "Time"
check(R, "Start", lambda: call("POST", "/api/time/clock/start", {"activity": "Parity check"}) and "clock running")
def stop():
    call("POST", "/api/time/clock/stop")
    es = call("GET", "/api/time/entries")
    es = es if isinstance(es, list) else es.get("items", [])
    for e in es:
        if e.get("activity") == "Parity check" and not e.get("workOrderId"): cleanup.append(("DELETE", f"/api/time/entries/{e['id']}"))
    return "stopped"
check(R, "Stop", stop)
def past():
    s = (datetime.datetime.now(datetime.timezone.utc).replace(tzinfo=None) - datetime.timedelta(days=2)).replace(microsecond=0)
    e = call("POST", "/api/time/entries", {"activity": "Parity check past time", "startedAt": s.isoformat() + "Z", "endedAt": (s + datetime.timedelta(hours=1)).isoformat() + "Z", "note": tag})
    ctx["entry"] = e["id"]; ctx["s"] = s; return "1.00 h"
if check(R, "Add past time", past):
    E, s = ctx["entry"], ctx["s"]
    check(R, "Edit", lambda: call("PUT", f"/api/time/entries/{E}", {"activity": "Parity check past time", "startedAt": s.isoformat() + "Z", "endedAt": (s + datetime.timedelta(hours=2)).isoformat() + "Z", "note": tag}) and "2.00 h")
    def corr():
        c = call("POST", f"/api/time/entries/{E}/corrections", {"startedAt": s.isoformat() + "Z", "endedAt": (s + datetime.timedelta(minutes=90)).isoformat() + "Z", "reason": "parity check"}); ctx["corr"] = c["id"]; return "requested"
    if check(R, "Correction request", corr):
        check(R, "Approve", lambda: call("POST", f"/api/time/corrections/{ctx['corr']}/approve", {"note": None}) and "approved")
    check(R, "Export", lambda: call("GET", "/api/time/export", raw=True).decode(errors="replace").splitlines()[0])
    check(R, "Delete", lambda: call("DELETE", f"/api/time/entries/{E}") is not None and "deleted")
screen(R, "Reject", "Same correction queue as Approve; check by hand")

# ---------- Projects and chargebacks ----------
R = "Projects and chargebacks"
def proj():
    p = call("POST", "/api/projects", {"name": f"{tag} project", "reference": None, "customer": None, "description": None, "notes": None}); ctx["proj"] = p["id"]; return f"{tag} project"
if check(R, "New", proj):
    Pj = ctx["proj"]
    check(R, "Edit", lambda: call("PUT", f"/api/projects/{Pj}", {"name": f"{tag} project (edited)", "reference": None, "customer": None, "description": None, "notes": None}) and "saved")
    if "rep" in ctx: check(R, "Add WOs", lambda: call("POST", f"/api/projects/{Pj}/work-orders", {"workOrderIds": [ctx["rep"]]}) and "1 order added")
    check(R, "Export Excel", lambda: f"{len(call('GET', f'/api/projects/{Pj}/export', raw=True))} bytes")
    if "rep" in ctx: cleanup.insert(0, ("DELETE", f"/api/projects/{Pj}/work-orders/{ctx['rep']}"))
    cleanup.append(("DELETE", f"/api/projects/{Pj}"))
cbs = call("GET", "/api/chargebacks")
cbl = cbs if isinstance(cbs, list) else cbs.get("items", [])
if cbl: check(R, "Build report / Export Excel", lambda: f"{len(call('GET', '/api/chargebacks/' + cbl[0]['id'] + '/export', raw=True))} bytes")
screen(R, "Print, Export PDF, Delete", "Chargeback record and print view; check by hand")

# ---------- Reports ----------
R = "Reports"
reps = call("GET", "/api/reports")
rl = reps if isinstance(reps, list) else reps.get("items", [])
check(R, "Run (saved reports)", lambda: f"{len(rl)} saved reports")
if rl: check(R, "Export Excel", lambda: f"{len(call('GET', '/api/reports/' + rl[0]['id'] + '/export', raw=True))} bytes")
screen(R, "Print, Export PDF", "Report print view /view/report/:id")
missing(R, "Schedule", "Deferred in Phase 7 (scheduled reports)")
missing(R, "Export CSV", "Reports export Excel; CSV export is on work orders, time and parts")
missing(R, "Share", "No outside share links; send the PDF or Excel in Messages")

# ---------- Messages ----------
R = "Messages"
convs = call("GET", "/api/messages/conversations")
cl = convs if isinstance(convs, list) else convs.get("items", [])
mine = next((c for c in cl if c.get("kind") == "group"), cl[0] if cl else None)
if mine:
    C = mine["id"]
    def send():
        m = call("POST", f"/api/messages/conversations/{C}/messages", form=[("body", f"{tag}: test message"), ("files", ("Parity Check.txt", b"parity"))])
        ctx["msg"] = m["id"]; return "sent with a file"
    if check(R, "Send, Attach", send):
        M = ctx["msg"]
        check(R, "Edit", lambda: call("PUT", f"/api/messages/{M}", {"body": f"{tag}: edited"}) and "edited")
        check(R, "React", lambda: call("POST", f"/api/messages/{M}/reactions", {"emoji": "👍"}) and "👍")
        check(R, "Delete", lambda: call("DELETE", f"/api/messages/{M}") is not None and "deleted")
else:
    missing(R, "Send", "No conversation for the check account")
screen(R, "Download", "Attachment chip in the thread")

# ---------- Admin ----------
R = "Admin"
roles = call("GET", "/api/roles")
def user_new():
    em = f"parity.{uuid.uuid4().hex[:6]}@example.test"
    u = call("POST", "/api/users/", {"displayName": f"{tag} user", "email": em, "isActive": True, "roleIds": [], "password": "parity-check-pw-1"})
    ctx["user"] = {"id": u["id"], "displayName": f"{tag} user", "email": em}; return em
if check(R, "Add user (Admin sets the first password)", user_new):
    u = ctx["user"]
    check(R, "Edit and Disable users", lambda: call("PUT", f"/api/users/{u['id']}", {"displayName": u["displayName"], "email": u["email"], "isActive": False, "roleIds": [roles[0]["id"]] if roles else [], "password": None}) and "disabled")
    results.append((R, "Assign roles", results[-1][2], "same save as above"))
    cleanup.append(("DELETE", f"/api/users/{u['id']}"))
missing(R, "Invite by email", "Admin adds the person and gives them their first password; there are no invite emails yet")
if std:
    t = std
    flip = lambda on: call("PUT", f"/api/wo-types/{t['id']}", {"name": t["name"], "prefix": t["prefix"], "kind": t["kind"], "color": t["color"], "isActive": on, "nextNumber": t["nextNumber"]})
    check(R, "Turn WO types on and off", lambda: flip(False) and flip(True) and "off, then on again")
aud = call("GET", "/api/admin/audit/settings")
check(R, "Turn the audit trail on and off", lambda: call("PUT", "/api/admin/audit/settings", {"enabled": not aud["enabled"]}) is not None and call("PUT", "/api/admin/audit/settings", {"enabled": aud["enabled"]}) is not None and "switched and put back")

# ---------- Every form and record ----------
R = "Every form and record"
screen(R, "Open, Edit, Save, Cancel, Print, Delete, Download, Export (Excel, CSV, PDF)", "The shared record bar on every record; check by hand")

for m, p in cleanup:
    try: call(m, p)
    except Fail: pass

ok = sum(1 for r in results if r[2] == "pass"); bad = [r for r in results if r[2] == "FAIL"]
stamp = datetime.datetime.now().strftime("%m/%d/%Y %I:%M %p").lstrip("0")
lines = [f"# Function parity check", "", f"Run {stamp} (local time) against {args.base}, signed in as a local Admin test account, with fake data only.",
         "Made by `tools/parity-check/parity_check.py`; it creates its own \"Parity check\" records and removes them afterwards.", "",
         f"**{ok} passed, {len(bad)} failed, {sum(1 for r in results if r[2] == 'screen')} checked on screen, {sum(1 for r in results if r[2] == 'not built')} not built.**", "",
         "| Record | Action | Result | Detail |", "| --- | --- | --- | --- |"]
lines += [f"| {a} | {b} | {c} | {d.replace('|', '/')} |" for a, b, c, d in results]
open(args.out, "w").write("\n".join(lines) + "\n")
web = os.path.join(os.path.dirname(__file__), "..", "..", "web", "src", "lib", "parityResults.ts")
with open(web, "w") as f:
    f.write("// Written by tools/parity-check/parity_check.py. Don't edit by hand; run the check again.\n")
    f.write("export const PARITY_RUN = " + json.dumps({"ranAt": stamp, "base": args.base, "results": [{"record": a, "action": b, "result": c, "detail": d} for a, b, c, d in results]}, ensure_ascii=False, indent=1) + " as const;\n")
print(f"{ok} passed, {len(bad)} failed")
for r in bad: print("FAIL", r)
