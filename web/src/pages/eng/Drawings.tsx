import { useCallback, useEffect, useRef, useState, type DragEvent } from "react";
import { Link, useNavigate } from "react-router-dom";
import { api, upload } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import type { DrawingRow, Line } from "../../lib/eng";
import { numberFromFileName, REV_STATUSES, statusTone } from "../../lib/eng";
import { fromDrop, fromInput, type Picked } from "../../lib/files";
import { PrintButton } from "../../components/RecordBar";
import { Modal } from "../../components/Modal";
import { EngFrame } from "./EngFrame";
import { LinkByNumber } from "./LinkDialogs";

export function Drawings() {
  const { can } = useAuth();
  const navigate = useNavigate();
  const [rows, setRows] = useState<DrawingRow[] | null>(null);
  const [lines, setLines] = useState<Line[]>([]);
  const [lineId, setLineId] = useState("");
  const [q, setQ] = useState("");
  const [error, setError] = useState("");
  const [picked, setPicked] = useState<Picked[] | null>(null);
  const [linking, setLinking] = useState(false);
  const [dropping, setDropping] = useState(false);
  const filesInput = useRef<HTMLInputElement>(null);
  const folderInput = useRef<HTMLInputElement>(null);

  const load = useCallback(() => api<DrawingRow[]>(`/api/eng/drawings?q=${encodeURIComponent(q)}${lineId ? `&lineId=${lineId}` : ""}`).then(setRows).catch((e) => setError(e.message)), [q, lineId]);
  useEffect(() => { const t = setTimeout(load, 150); return () => clearTimeout(t); }, [load]);
  useEffect(() => { api<Line[]>("/api/eng/lines").then(setLines).catch(() => undefined); }, []);

  const onDrop = async (e: DragEvent) => {
    e.preventDefault(); setDropping(false);
    if (!can("drawings.add")) return;
    const items = await fromDrop(e.dataTransfer);
    if (items.length) setPicked(items);
  };

  return (
    <EngFrame title="Drawings" wide
      actions={<>
        {can("drawings.add") && <button className="btn primary" onClick={() => filesInput.current?.click()}>Import drawings</button>}
        {can("drawings.add") && <button className="btn dark" onClick={() => folderInput.current?.click()}>Import folder</button>}
      </>}>
      <input ref={filesInput} type="file" multiple hidden onChange={(e) => { const p = fromInput(e.target.files); if (p.length) setPicked(p); e.target.value = ""; }} />
      <input ref={folderInput} type="file" multiple hidden {...{ webkitdirectory: "", directory: "" }} onChange={(e) => { const p = fromInput(e.target.files); if (p.length) setPicked(p); e.target.value = ""; }} />
      {error && <div className="error">{error}</div>}
      <div className="pm-tools no-print">
        <input type="search" className="pm-search" placeholder="Search drawing number or title" value={q} onChange={(e) => setQ(e.target.value)} />
        <select value={lineId} onChange={(e) => setLineId(e.target.value)}>
          <option value="">All product lines</option>
          {lines.map((l) => <option key={l.id} value={l.id}>{l.name}</option>)}
        </select>
        <span className="spacer" />
        {can("parts.link") && <button className="btn" onClick={() => setLinking(true)}>Link parts</button>}
        <span className="count">{rows?.length ?? 0} drawings</span>
        <PrintButton />
      </div>
      <div className={`dropzone ${dropping ? "drop" : ""}`}
        onDragOver={(e) => { if (can("drawings.add") && Array.from(e.dataTransfer.types).includes("Files")) { e.preventDefault(); setDropping(true); } }}
        onDragLeave={() => setDropping(false)} onDrop={onDrop}>
        {rows && rows.length > 0 && (
          <table className="grid-table">
            <thead><tr><th>Drawing number</th><th>Title</th><th>Product line</th><th>Rev</th><th>Status</th><th>File</th><th className="num">Parts</th><th>Check-out</th></tr></thead>
            <tbody>
              {rows.map((d) => (
                <tr key={d.id} onClick={() => navigate(`/engineering/drawings/${d.id}`)}>
                  <td className="strong mono"><Link to={`/engineering/drawings/${d.id}`}>{d.drawingNumber}</Link></td>
                  <td>{d.title}</td>
                  <td>{d.lineName ?? <span className="muted">—</span>}</td>
                  <td className="mono">{d.revision || <span className="muted">none</span>}</td>
                  <td><span className={`stat t-${statusTone(d.status)}`}>{d.status}</span></td>
                  <td className="mono small">{d.fileName}</td>
                  <td className="num mono">{d.parts}</td>
                  <td>{d.checkedOutByName && <span className="lock">Out · {d.checkedOutByName}</span>}</td>
                </tr>
              ))}
            </tbody>
          </table>
        )}
        {rows && rows.length === 0 && (
          <div className="drop-empty"><b>{q || lineId ? "No drawings match" : "No drawings yet"}</b>
            {can("drawings.add") && !q && <span>Drop drawing files or a whole folder here. You confirm each drawing number and revision before anything is saved.</span>}</div>
        )}
      </div>
      {picked && <DrawingImport items={picked} lines={lines} onClose={() => setPicked(null)} onSaved={load} />}
      {linking && <LinkByNumber title="Link parts to drawings" scope={{}} onClose={() => setLinking(false)} onSaved={load} />}
    </EngFrame>
  );
}

type Row = { item: Picked; number: string; revision: string; include: boolean };
type Result = { fileName: string; number: string; outcome: string; message: string | null };

/** The person confirms every drawing number and revision. The file name is kept exactly; revisions are never read from it. */
function DrawingImport({ items, lines, onClose, onSaved }: { items: Picked[]; lines: Line[]; onClose: () => void; onSaved: () => void }) {
  const [rows, setRows] = useState<Row[]>(() => items.map((item) => ({ item, number: numberFromFileName(item.file.name), revision: "", include: true })));
  const [lineId, setLineId] = useState("");
  const [status, setStatus] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [results, setResults] = useState<Result[] | null>(null);
  const set = (i: number, patch: Partial<Row>) => setRows((r) => r.map((x, j) => (j === i ? { ...x, ...patch } : x)));
  const chosen = rows.filter((r) => r.include);

  const send = async () => {
    setBusy(true);
    try {
      const form = new FormData();
      form.append("status", status);
      if (lineId) form.append("lineId", lineId);
      for (const r of chosen) { form.append("files", r.item.file, r.item.file.name); form.append("numbers", r.number); form.append("revisions", r.revision); }
      const res = await upload<{ added: number; results: Result[] }>("/api/eng/drawings/import", form);
      setResults(res.results);
      onSaved();
    } catch (e) { setError((e as Error).message); }
    setBusy(false);
  };

  if (results) {
    return (
      <Modal title={`${results.filter((r) => r.outcome === "created").length} of ${results.length} drawings added`} onClose={onClose} wide>
        <ul className="results-list">{results.map((r, i) => (
          <li key={i} className={`r-${r.outcome === "created" ? "created" : r.outcome === "conflict" ? "conflict" : "invalid"}`}>
            <span className="r-tag">{r.outcome === "created" ? "Added" : r.outcome === "conflict" ? "Number taken" : "Not added"}</span>
            <span className="mono b">{r.number}</span><span className="mono small">{r.fileName}</span>{r.message && <span className="r-msg">{r.message}</span>}
          </li>))}</ul>
      </Modal>
    );
  }
  return (
    <Modal title={`Import ${items.length} drawing ${items.length === 1 ? "file" : "files"}`} onClose={onClose} wide
      actions={<button className="rb primary" disabled={busy || !status || chosen.length === 0 || chosen.some((r) => !r.number.trim())} onClick={send}>{busy ? "Saving…" : `Add ${chosen.length} drawings`}</button>}>
      {error && <div className="error">{error}</div>}
      <p className="muted">Each drawing number starts as the file name without its extension. Check it and change it if needed. Type the revision if you know it; it is never taken from the file name. Files are kept exactly as they are.</p>
      <div className="fields row">
        <label>Status of these drawings<select value={status} onChange={(e) => setStatus(e.target.value)}><option value="">Pick one…</option>{REV_STATUSES.map((s) => <option key={s}>{s}</option>)}</select></label>
        <label>Product line <small>optional</small><select value={lineId} onChange={(e) => setLineId(e.target.value)}><option value="">None</option>{lines.map((l) => <option key={l.id} value={l.id}>{l.name}</option>)}</select></label>
      </div>
      <div className="sheet-scroll short">
        <table className="sheet edit">
          <thead><tr><th /><th>File (kept as is)</th><th>Drawing number</th><th>Revision</th></tr></thead>
          <tbody>{rows.map((r, i) => (
            <tr key={i} className={r.include ? "" : "off"}>
              <th><input type="checkbox" checked={r.include} onChange={(e) => set(i, { include: e.target.checked })} /></th>
              <td className="mono">{r.item.path}</td>
              <td><input value={r.number} onChange={(e) => set(i, { number: e.target.value })} /></td>
              <td><input value={r.revision} placeholder="—" onChange={(e) => set(i, { revision: e.target.value })} className="rev-in" /></td>
            </tr>))}</tbody>
        </table>
      </div>
    </Modal>
  );
}
