import { useCallback, useEffect, useLayoutEffect, useRef, useState, type PointerEvent as RPointerEvent } from "react";
import { Link, useNavigate, useParams } from "react-router-dom";
import { api, upload } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import { useTabTitle } from "../../lib/tabsContext";
import type { DrawingDetail, DrawingFolder, Line, MarkupRec } from "../../lib/eng";
import { REV_STATUSES, statusTone } from "../../lib/eng";
import { fmtSize } from "../../lib/files";
import { RecordBar } from "../../components/RecordBar";
import { Modal } from "../../components/Modal";
import { DrawingViewer, type Tool } from "../../components/DrawingViewer";
import { fmtDate } from "../admin/AdminFrame";
import { EngFrame } from "./EngFrame";
import { EditApproval } from "../../components/EditApproval";
import { LinkByNumber } from "./LinkDialogs";
import { SourceBadge } from "../../components/SourceBadge";
import { MoveToFolder } from "./Drawings";
import { ChangeHistory } from "../../components/ChangeHistory";
import { ViewWord } from "../../components/ViewWord";
import { Copy } from "../../components/Copy";

const ZOOMS = [0.5, 0.75, 1, 1.25, 1.5, 2, 3, 4];

function stepZoom(zoom: number, dir: number) {
  const i = ZOOMS.indexOf(zoom);
  const idx = i < 0 ? ZOOMS.indexOf(1) : i;
  const n = idx + dir;
  if (n < 0 || n >= ZOOMS.length) return zoom;
  return ZOOMS[n];
}

type ZoomAnchor = { fx: number; fy: number; cx: number; cy: number };

function rememberAnchor(el: HTMLElement, clientX: number, clientY: number, slot: { current: ZoomAnchor | null }) {
  const viewer = el.querySelector(".viewer");
  if (!(viewer instanceof HTMLElement)) return;
  const r = viewer.getBoundingClientRect();
  if (r.width < 1 || r.height < 1) return;
  slot.current = { fx: (clientX - r.left) / r.width, fy: (clientY - r.top) / r.height, cx: clientX, cy: clientY };
}

export function DrawingRecord() {
  const { id } = useParams();
  const navigate = useNavigate();
  const { can, state } = useAuth();
  const meId = state.status === "signedIn" ? state.me.id : "";
  const [d, setD] = useState<DrawingDetail | null>(null);
  const [lines, setLines] = useState<Line[]>([]);
  const [error, setError] = useState("");
  const [editing, setEditing] = useState(false);
  const [form, setForm] = useState({ drawingNumber: "", title: "", productLineId: "", vendor: "" });
  const [revId, setRevId] = useState<string | null>(null);
  const [marks, setMarks] = useState<MarkupRec[]>([]);
  const [tool, setTool] = useState<Tool>("none");
  const [selMark, setSelMark] = useState<string | null>(null);
  const [revising, setRevising] = useState(false);
  const [linking, setLinking] = useState(false);
  const [moving, setMoving] = useState<DrawingFolder[] | null>(null);
  const [releasing, setReleasing] = useState(false);
  useTabTitle(d?.drawingNumber);

  const load = useCallback(() => api<DrawingDetail>(`/api/eng/drawings/${id}`).then(setD).catch((e) => setError(e.message)), [id]);
  useEffect(() => { load(); api<Line[]>("/api/eng/lines").then(setLines).catch(() => undefined); }, [load]);
  const rev = d?.revisions.find((r) => r.id === revId) ?? d?.revisions[0];
  const ext = rev?.fileName.split(".").pop()?.toLowerCase() ?? "";
  const kind = ext === "pdf" ? "pdf" : ["png", "jpg", "jpeg", "gif", "webp"].includes(ext) ? "image" : "none";
  const revKey = rev?.id ?? "";
  const [zoomState, setZoomState] = useState({ id: "", zoom: 1 });
  const zoom = zoomState.id === revKey ? zoomState.zoom : 1;
  const zoomRef = useRef(zoom);
  const revKeyRef = useRef(revKey);
  const viewRef = useRef<HTMLDivElement>(null);
  const zoomAnchor = useRef<ZoomAnchor | null>(null);
  const pan = useRef<{ id: number; x: number; y: number; sl: number; st: number; boxY: boolean; on: boolean } | null>(null);
  const [panning, setPanning] = useState(false);
  zoomRef.current = zoom;
  revKeyRef.current = revKey;
  const loadMarks = useCallback(() => { if (rev) api<MarkupRec[]>(`/api/eng/drawings/revisions/${rev.id}/markups`).then(setMarks).catch(() => setMarks([])); }, [rev?.id]);
  useEffect(() => { loadMarks(); setSelMark(null); }, [loadMarks]);
  useEffect(() => {
    zoomAnchor.current = null;
    if (viewRef.current) viewRef.current.scrollLeft = 0;
  }, [revKey]);
  // Keep the spot under the pointer (or the middle of the drawing) still when the zoom changes.
  useLayoutEffect(() => {
    const a = zoomAnchor.current;
    const el = viewRef.current;
    if (!a || !el) return;
    const viewer = el.querySelector(".viewer");
    zoomAnchor.current = null;
    if (!(viewer instanceof HTMLElement)) return;
    const r = viewer.getBoundingClientRect();
    const dx = r.left + a.fx * r.width - a.cx;
    const dy = r.top + a.fy * r.height - a.cy;
    if (dx) el.scrollLeft += dx;
    if (!dy) return;
    if (el.scrollHeight > el.clientHeight + 2) el.scrollTop += dy;
    else window.scrollBy(0, dy);
  }, [zoom]);
  useEffect(() => {
    if (kind === "none") return;
    const el = viewRef.current;
    if (!el) return;
    let acc = 0;
    const onWheel = (e: WheelEvent) => {
      if (e.deltaY === 0) return;
      e.preventDefault();
      let dy = e.deltaY;
      if (e.deltaMode === 1) dy *= 16;
      else if (e.deltaMode === 2) dy *= el.clientHeight || 800;
      if (acc !== 0 && Math.sign(dy) !== Math.sign(acc)) acc = 0;
      acc += dy;
      if (Math.abs(acc) < (e.ctrlKey ? 12 : 40)) return;
      acc = 0;
      const next = stepZoom(zoomRef.current, dy > 0 ? -1 : 1);
      if (next === zoomRef.current) return;
      rememberAnchor(el, e.clientX, e.clientY, zoomAnchor);
      zoomRef.current = next;
      setZoomState({ id: revKeyRef.current, zoom: next });
    };
    el.addEventListener("wheel", onWheel, { passive: false });
    return () => el.removeEventListener("wheel", onWheel);
  }, [kind, revKey]);

  if (!d) return <EngFrame title="Drawings">{error && <div className="error">{error}</div>}</EngFrame>;
  const act = async (fn: () => Promise<unknown>) => { try { await fn(); setError(""); await load(); } catch (e) { setError((e as Error).message); } };
  const lockedByOther = !!d.checkedOutById && d.checkedOutById !== meId;
  const mine = d.checkedOutById === meId;
  const fileUrl = rev ? `/api/eng/drawings/revisions/${rev.id}/file` : "";
  const selected = marks.find((m) => m.id === selMark);
  const current = d.revisions.find((r) => r.status === "Released");
  const setStatus = (s: string) => {
    if (!rev) return;
    const hasEarlier = d.revisions.some((r) => r.seq < rev.seq);
    if (s === "Released" && rev.status !== "Released" && hasEarlier) { setReleasing(true); return; }
    act(() => api(`/api/eng/drawings/${d.id}/revisions/${rev.id}/status`, { method: "PUT", body: { status: s } }));
  };
  const zoomAt = ZOOMS.indexOf(zoom);
  const applyZoom = (next: number) => {
    const el = viewRef.current;
    if (next === zoom) {
      if (next === 1 && el) el.scrollLeft = 0;
      return;
    }
    if (el) {
      const viewer = el.querySelector(".viewer");
      if (viewer instanceof HTMLElement) {
        const r = viewer.getBoundingClientRect();
        const s = el.getBoundingClientRect();
        const left = Math.max(r.left, s.left, 0);
        const right = Math.min(r.right, s.right, window.innerWidth);
        const top = Math.max(r.top, 0);
        const bottom = Math.min(r.bottom, window.innerHeight);
        const cx = right - left >= 8 ? (left + right) / 2 : r.left + r.width / 2;
        const cy = bottom - top >= 8 ? (top + bottom) / 2 : r.top + r.height / 2;
        rememberAnchor(el, cx, cy, zoomAnchor);
      }
    }
    zoomRef.current = next;
    setZoomState({ id: revKey, zoom: next });
  };
  // Drag pans only while Select is on, so Pen, Box and Note still draw.
  const panDown = (e: RPointerEvent<HTMLDivElement>) => {
    if (tool !== "none" || zoom <= 1 || e.button !== 0 || pan.current) return;
    if (e.target === e.currentTarget) return;
    if (e.target instanceof Element && e.target.closest("button, a, input, textarea, .mk, .note-pin")) return;
    const boxY = e.currentTarget.scrollHeight > e.currentTarget.clientHeight + 2;
    pan.current = {
      id: e.pointerId, x: e.clientX, y: e.clientY, sl: e.currentTarget.scrollLeft,
      st: boxY ? e.currentTarget.scrollTop : (document.scrollingElement?.scrollTop ?? 0), boxY, on: false,
    };
  };
  const panMove = (e: RPointerEvent<HTMLDivElement>) => {
    const p = pan.current;
    if (!p || p.id !== e.pointerId) return;
    const dx = e.clientX - p.x;
    const dy = e.clientY - p.y;
    if (!p.on) {
      if (dx * dx + dy * dy < 16) return;
      p.on = true;
      e.currentTarget.setPointerCapture(e.pointerId);
      setPanning(true);
    }
    e.preventDefault();
    e.currentTarget.scrollLeft = p.sl - dx;
    if (p.boxY) e.currentTarget.scrollTop = p.st - dy;
    else if (document.scrollingElement) document.scrollingElement.scrollTop = p.st - dy;
  };
  const panEnd = (e: RPointerEvent<HTMLDivElement>) => {
    const p = pan.current;
    if (!p || p.id !== e.pointerId) return;
    pan.current = null;
    if (!p.on) return;
    setPanning(false);
    const el = e.currentTarget;
    const suppress = (ev: Event) => { ev.preventDefault(); ev.stopPropagation(); };
    el.addEventListener("click", suppress, true);
    window.setTimeout(() => el.removeEventListener("click", suppress, true), 0);
  };
  const scrollClass = ["viewer-scroll", zoom > 1 ? "zoomed" : "", zoom < 1 ? "shrunk" : "", zoom > 1 && tool === "none" ? "can-pan" : "", panning ? "panning" : ""].filter(Boolean).join(" ");

  return (
    <EngFrame title="Drawings" wide bare>
      <nav className="crumbs no-print"><Link to="/engineering/drawings">Drawings</Link><span><i>/</i><a>{d.drawingNumber}</a></span></nav>
      {error && <div className="error">{error}</div>}
      {rev?.status === "Superseded" && (
        <div className="banner superseded">
          <span>Superseded: {rev.revision ? `Rev ${rev.revision}` : "this revision"} is not the current revision.</span>
          {current && current.id !== rev.id ? <button className="mini no-print" onClick={() => setRevId(current.id)}>Open current Rev {current.revision || "—"}</button> : <span className="muted">No revision is released.</span>}
        </div>
      )}
      <div className="dwg-layout">
        <div>
          <article className="record full">
            <div className="record-head">
              <div>
                <div className="record-kind">Drawing{d.lineName && ` · ${d.lineName}`} · {d.folderName ? `Folder: ${d.folderName}` : "No folder"}</div>
                <div className="dwg-title-row"><SourceBadge source={d.source ?? d.vendor} /><h1 className="record-title mono">{d.drawingNumber}<Copy value={d.drawingNumber} label="drawing number" /></h1></div>
                {d.title && <div className="record-sub">{d.title}</div>}
              </div>
              <RecordBar editing={editing} canEdit={can("drawings.edit") && !lockedByOther} canDelete={can("drawings.delete") && !lockedByOther} recordName={`drawing ${d.drawingNumber} with every revision and markup`}
                onEdit={() => { setForm({ drawingNumber: d.drawingNumber, title: d.title ?? "", productLineId: d.productLineId ?? "", vendor: d.vendor ?? "" }); setEditing(true); }}
                onSave={() => act(async () => { await api(`/api/eng/drawings/${d.id}`, { method: "PUT", body: { ...form, productLineId: form.productLineId || null } }); setEditing(false); })}
                onCancel={() => (editing ? setEditing(false) : navigate("/engineering/drawings"))}
                onDelete={async () => { try { await api(`/api/eng/drawings/${d.id}`, { method: "DELETE" }); navigate("/engineering/drawings"); } catch (e) { setError((e as Error).message); } }} />
            </div>
            {editing && (
              <div className="fields two">
                <label>Drawing number<input value={form.drawingNumber} onChange={(e) => setForm({ ...form, drawingNumber: e.target.value })} /></label>
                <label>Title<input value={form.title} onChange={(e) => setForm({ ...form, title: e.target.value })} /></label>
                <label>Product line<select value={form.productLineId} onChange={(e) => setForm({ ...form, productLineId: e.target.value })}><option value="">None</option>{lines.map((l) => <option key={l.id} value={l.id}>{l.name}</option>)}</select></label>
                <label>Source <small>Jinbo, Sensen, or leave blank</small><input value={form.vendor} maxLength={40} onChange={(e) => setForm({ ...form, vendor: e.target.value })} /></label>
              </div>
            )}
            <div className="file-actions no-print">
              {rev && <a className="btn primary" href={fileUrl}>Download {rev.revision ? `Rev ${rev.revision}` : "file"}</a>}
              {rev && <ViewWord name={rev.fileName} to={`/engineering/drawings/revisions/${rev.id}/view`} />}
              {rev && <EditApproval area="drawings" subjectType="drawing" subjectId={d.id} version={rev.seq} name={d.drawingNumber} />}
              {can("drawings.revise") && !lockedByOther && <button className="btn" onClick={() => setRevising(true)}>Revise</button>}
              {can("drawings.edit") && !d.checkedOutById && <button className="btn" onClick={() => act(() => api(`/api/eng/drawings/${d.id}/checkout`, { method: "POST" }))}>Check out to edit</button>}
              {(mine || (lockedByOther && can("drawings.revise"))) && <button className="btn ghost" onClick={() => act(() => api(`/api/eng/drawings/${d.id}/undo-checkout`, { method: "POST" }))}>{mine ? "Undo check-out" : "Release check-out"}</button>}
              {can("drawings.edit") && <button className="btn ghost" onClick={() => api<DrawingFolder[]>("/api/eng/drawings/folders").then(setMoving).catch((e) => setError(e.message))}>Move to folder</button>}
              {d.checkedOutByName && <span className="lock">Checked out by {mine ? "you" : d.checkedOutByName} · {fmtDate(d.checkedOutAt!)}</span>}
            </div>
            {mine && <div className="drop-hint inset">Edit the file on your computer, then use Revise to check it back in with the revision you give it.</div>}
          </article>

          <div className="viewer-bar no-print">
            <b className="mono">{rev ? (rev.revision ? `Rev ${rev.revision}` : "No revision") : ""}</b>
            {rev && <span className={`stat t-${statusTone(rev.status)}`}>{rev.status}</span>}
            <span className="mono small">{rev?.fileName}</span>
            <span className="spacer" />
            {kind !== "none" && (
              <div className="tools viewer-zoom" role="group" aria-label="Zoom">
                <button aria-label="Zoom out" title="Zoom out" disabled={zoomAt <= 0} onClick={() => applyZoom(stepZoom(zoom, -1))}>−</button>
                <b className="mono" aria-live="polite">{Math.round(zoom * 100)}%</b>
                <button aria-label="Zoom in" title="Zoom in" disabled={zoomAt >= ZOOMS.length - 1} onClick={() => applyZoom(stepZoom(zoom, 1))}>+</button>
                <button title="Fit width" onClick={() => applyZoom(1)}>Fit width</button>
              </div>
            )}
            {can("drawings.edit") && kind !== "none" && (
              <div className="tools" role="toolbar" aria-label="Markup tools">
                {(["none", "pen", "box", "note"] as Tool[]).map((t) => (
                  <button key={t} className={tool === t ? "on" : ""} onClick={() => setTool(t)}>{t === "none" ? "Select" : t === "pen" ? "Pen" : t === "box" ? "Box" : "Note"}</button>
                ))}
              </div>
            )}
          </div>
          {rev && (
            <div ref={viewRef} className={scrollClass} onPointerDown={zoom > 1 ? panDown : undefined} onPointerMove={zoom > 1 ? panMove : undefined} onPointerUp={zoom > 1 ? panEnd : undefined} onPointerCancel={zoom > 1 ? panEnd : undefined}>
              <DrawingViewer src={fileUrl} kind={kind} marks={marks} tool={tool} selectedId={selMark} onSelect={setSelMark} zoom={zoom}
                onAdd={async (m) => { try { await api(`/api/eng/drawings/revisions/${rev.id}/markups`, { method: "POST", body: { ...m, color: "#e0261b" } }); loadMarks(); } catch (e) { setError((e as Error).message); } }} />
            </div>
          )}
          {kind !== "none" && <div className="drop-hint">Markups sit on their own layer. The drawing file is never changed.</div>}
        </div>

        <aside className="dwg-side">
          <section className="versions">
            <div className="section-label flush">Revisions</div>
            <ol>
              {d.revisions.map((r) => (
                <li key={r.id} className={r.id === rev?.id ? "on" : ""}>
                  <button className="v-pick" onClick={() => setRevId(r.id)}>
                    <b>{r.revision || "—"}</b><span className={`cur t-${statusTone(r.status)}`}>{r.status}</span>
                    <small>{fmtDate(r.createdAt)}{r.createdByName && ` · ${r.createdByName}`} · {fmtSize(r.size)}{r.markups > 0 && ` · ${r.markups} marks`}</small>
                    {r.note && <em><b>What changed:</b> {r.note}</em>}
                  </button>
                  <a className="v-dl" href={`/api/eng/drawings/revisions/${r.id}/file`} title="Download">↓</a>
                </li>
              ))}
            </ol>
            {can("drawings.revise") && rev && (
              <div className="rev-status no-print">
                <span>Set {rev.revision ? `Rev ${rev.revision}` : "this revision"}:</span>
                {REV_STATUSES.map((s) => <button key={s} className={rev.status === s ? "on" : ""} onClick={() => setStatus(s)}>{s}</button>)}
              </div>
            )}
          </section>

          <section className="side-card">
            <div className="side-head">Markups <b>{marks.length}</b></div>
            {marks.length === 0 && <p className="muted pad">{can("drawings.edit") ? "Pick Pen, Box or Note above the drawing to mark it up." : "No markups on this revision."}</p>}
            <ul className="mark-list">
              {marks.map((m) => (
                <li key={m.id} className={m.id === selMark ? "sel" : ""} onClick={() => setSelMark(m.id)}>
                  <span className="mk-kind">{m.kind}</span><span>{m.text ?? `Page ${m.page}`}</span><small>{m.createdByName}</small>
                </li>
              ))}
            </ul>
            {selected && can("drawings.edit") && (
              <button className="btn ghost danger-text" onClick={async () => { await api(`/api/eng/drawings/markups/${selected.id}`, { method: "DELETE" }); setSelMark(null); loadMarks(); }}>Remove selected mark</button>
            )}
          </section>

          <section className="side-card">
            <div className="side-head">Linked parts <b>{d.parts.length}</b></div>
            {can("parts.link") && <button className="btn wide no-print" onClick={() => setLinking(true)}>Link parts by Drawing number</button>}
            <ul className="mark-list">
              {d.parts.map((p) => (
                <li key={p.id}><Link className="mono b" to={`/engineering/parts/${p.id}`}>{p.partNumber}</Link><span>{p.line}</span>
                  {can("parts.link") && <button className="mini ghost no-print" onClick={() => act(() => api(`/api/eng/parts/${p.id}/link`, { method: "DELETE" }))}>Unlink</button>}</li>
              ))}
            </ul>
          </section>
        </aside>
      </div>

      {releasing && rev && <Release drawing={d} rev={rev} onClose={() => setReleasing(false)} onSaved={async () => { setReleasing(false); await load(); }} />}
      {revising && <Revise drawing={d} onClose={() => setRevising(false)} onSaved={async () => { setRevising(false); setRevId(null); await load(); }} />}
      {moving && <MoveToFolder ids={[d.id]} folders={moving} current={d.folderId} onClose={() => setMoving(null)} onSaved={async () => { setMoving(null); await load(); }} />}
      {linking && <LinkByNumber title={`Link parts · ${d.drawingNumber}`} scope={{ drawingId: d.id }} onClose={() => setLinking(false)} onSaved={load} />}
      <ChangeHistory type="drawing" id={d.id} />
    </EngFrame>
  );
}

/** The engineer picks the file and types the revision and status. Nothing is worked out for them. */
function Revise({ drawing, onClose, onSaved }: { drawing: DrawingDetail; onClose: () => void; onSaved: () => void }) {
  const [file, setFile] = useState<File | null>(null);
  const [revision, setRevision] = useState("");
  const [status, setStatus] = useState("");
  const [note, setNote] = useState("");
  const [supersede, setSupersede] = useState(true);
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  const releasing = status === "Released";
  const send = async () => {
    setBusy(true);
    try {
      const f = new FormData();
      f.append("file", file!); f.append("revision", revision); f.append("status", status); f.append("note", note); f.append("supersede", String(releasing && supersede));
      await upload(`/api/eng/drawings/${drawing.id}/revisions`, f);
      onSaved();
    } catch (e) { setError((e as Error).message); }
    setBusy(false);
  };
  return (
    <Modal title={`Revise ${drawing.drawingNumber}`} onClose={onClose}
      actions={<button className="rb primary" disabled={busy || !file || !revision.trim() || !status} onClick={send}>{busy ? "Saving…" : "Add revision"}</button>}>
      {error && <div className="error">{error}</div>}
      <div className="fields">
        <label>Drawing file <small>kept exactly as named</small><input type="file" onChange={(e) => setFile(e.target.files?.[0] ?? null)} /></label>
        <label>Revision <small>as on the drawing</small><input value={revision} onChange={(e) => setRevision(e.target.value)} /></label>
        <label>Status<select value={status} onChange={(e) => setStatus(e.target.value)}><option value="">Pick one…</option>{REV_STATUSES.map((s) => <option key={s}>{s}</option>)}</select></label>
        <label>What changed <small>optional</small><textarea rows={2} maxLength={400} value={note} onChange={(e) => setNote(e.target.value)} placeholder="e.g. Hole Ø changed from 6.0 to 6.5" /></label>
      </div>
      {releasing && drawing.revisions.some((r) => r.status === "Released")
        ? <label className="check"><input type="checkbox" checked={supersede} onChange={(e) => setSupersede(e.target.checked)} /> Mark the earlier released revisions Superseded</label>
        : <p className="muted">Earlier revisions keep their own status.</p>}
    </Modal>
  );
}

type Rev = DrawingDetail["revisions"][number];
/** Releasing a revision: say what changed (once), and optionally supersede the earlier released ones. */
function Release({ drawing, rev, onClose, onSaved }: { drawing: DrawingDetail; rev: Rev; onClose: () => void; onSaved: () => void }) {
  const [note, setNote] = useState(rev.note ?? "");
  const older = drawing.revisions.filter((r) => r.seq < rev.seq && r.status === "Released");
  const [supersede, setSupersede] = useState(true);
  const [error, setError] = useState("");
  const send = async () => {
    try { await api(`/api/eng/drawings/${drawing.id}/revisions/${rev.id}/status`, { method: "PUT", body: { status: "Released", note, supersedeOlder: older.length > 0 && supersede } }); onSaved(); }
    catch (e) { setError((e as Error).message); }
  };
  return (
    <Modal title={`Release ${drawing.drawingNumber} Rev ${rev.revision || "—"}`} onClose={onClose}
      actions={<button className="rb primary" onClick={send}>Release</button>}>
      {error && <div className="error">{error}</div>}
      <div className="fields">
        <label>What changed <small>optional</small><textarea rows={3} maxLength={400} value={note} onChange={(e) => setNote(e.target.value)} placeholder="e.g. Hole Ø changed from 6.0 to 6.5" /></label>
      </div>
      {older.length > 0 && <label className="check"><input type="checkbox" checked={supersede} onChange={(e) => setSupersede(e.target.checked)} /> Mark {older.map((r) => `Rev ${r.revision || "—"}`).join(", ")} Superseded</label>}
    </Modal>
  );
}
