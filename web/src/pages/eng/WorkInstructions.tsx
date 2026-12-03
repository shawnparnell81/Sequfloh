import { useCallback, useEffect, useState } from "react";
import { NewInspectionButton } from "../../lib/floor";
import { Link, useNavigate } from "react-router-dom";
import { api, upload } from "../../lib/api";
import { ATTACHMENT_TYPES, ImportButtons, MB, sendFile } from "../../lib/imports";
import { useAuth } from "../../lib/auth";
import type { Line, WiRow } from "../../lib/eng";
import { statusTone } from "../../lib/eng";
import { PrintButton } from "../../components/RecordBar";
import { Modal } from "../../components/Modal";
import { fmtDate } from "../admin/AdminFrame";
import { EngFrame } from "./EngFrame";

const STATUSES = ["", "Draft", "In review", "Released", "Archived"];

export function WorkInstructions() {
  const { can } = useAuth();
  const navigate = useNavigate();
  const [rows, setRows] = useState<WiRow[] | null>(null);
  const [lines, setLines] = useState<Line[]>([]);
  const [status, setStatus] = useState("");
  const [q, setQ] = useState("");
  const [adding, setAdding] = useState(false);
  const [error, setError] = useState("");
  const load = useCallback(() => api<WiRow[]>(`/api/eng/wi?status=${encodeURIComponent(status)}&q=${encodeURIComponent(q)}`).then(setRows).catch((e) => setError(e.message)), [status, q]);
  useEffect(() => { const t = setTimeout(load, 150); return () => clearTimeout(t); }, [load]);
  useEffect(() => { api<Line[]>("/api/eng/lines").then(setLines).catch(() => undefined); }, []);

  return (
    <EngFrame title="Work Instructions" actions={<><NewInspectionButton />{can("wi.edit") && <ImportButtons accept={ATTACHMENT_TYPES} maxBytes={10 * MB} send={sendFile("/api/eng/wi/import")} onDone={load} what="file" note="Each file becomes its own Draft work instruction. Its number and title are the file name without the extension; the revision is left blank for you to type. A file whose name matches an existing number is skipped." />}{can("wi.edit") && <button className="btn primary" onClick={() => setAdding(true)}>+ New work instruction</button>}</>}>
      {error && <div className="error">{error}</div>}
      <div className="pm-tools no-print">
        <input type="search" className="pm-search" placeholder="Search number or title" value={q} onChange={(e) => setQ(e.target.value)} />
        <div className="chips-filter">{STATUSES.map((s) => <button key={s} className={status === s ? "on" : ""} onClick={() => setStatus(s)}>{s || "Current"}</button>)}</div>
        <span className="spacer" /><PrintButton />
      </div>
      {rows && rows.length > 0 && (
        <table className="grid-table">
          <thead><tr><th>Number</th><th>Title</th><th>Product line</th><th>Rev</th><th>Status</th><th>Approved</th><th>File</th></tr></thead>
          <tbody>{rows.map((w) => (
            <tr key={w.id} onClick={() => navigate(`/engineering/wi/${w.id}`)}>
              <td className="strong mono"><Link to={`/engineering/wi/${w.id}`}>{w.number}</Link></td>
              <td>{w.title}</td><td>{w.lineName ?? <span className="muted">—</span>}</td><td className="mono">{w.revision}</td>
              <td><span className={`stat t-${statusTone(w.status)}`}>{w.status}</span></td>
              <td>{w.approvedAt && `${w.approvedByName} · ${fmtDate(w.approvedAt)}`}</td>
              <td className="mono small">{w.fileName}</td>
            </tr>))}</tbody>
        </table>
      )}
      {rows?.length === 0 && <div className="drop-empty"><b>No work instructions{status ? ` ${status.toLowerCase()}` : ""}</b>{can("wi.edit") && <span>Use New work instruction to add one from a Word, PDF or Excel file.</span>}</div>}
      {adding && <NewWi lines={lines} onClose={() => setAdding(false)} onSaved={(id) => navigate(`/engineering/wi/${id}`)} />}
    </EngFrame>
  );
}

function NewWi({ lines, onClose, onSaved }: { lines: Line[]; onClose: () => void; onSaved: (id: string) => void }) {
  const [f, setF] = useState({ number: "", title: "", revision: "", lineId: "", note: "" });
  const [file, setFile] = useState<File | null>(null);
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  const send = async () => {
    setBusy(true);
    try {
      const form = new FormData();
      Object.entries(f).forEach(([k, v]) => v && form.append(k, v));
      form.append("file", file!);
      const r = await upload<{ id: string }>("/api/eng/wi", form);
      onSaved(r.id);
    } catch (e) { setError((e as Error).message); }
    setBusy(false);
  };
  return (
    <Modal title="New work instruction" onClose={onClose}
      actions={<button className="rb primary" disabled={busy || !file || !f.number.trim() || !f.title.trim() || !f.revision.trim()} onClick={send}>{busy ? "Saving…" : "Save as draft"}</button>}>
      {error && <div className="error">{error}</div>}
      <div className="fields">
        <label>Number <small>your WI number</small><input value={f.number} onChange={(e) => setF({ ...f, number: e.target.value })} autoFocus /></label>
        <label>Title<input value={f.title} onChange={(e) => setF({ ...f, title: e.target.value })} /></label>
        <label>Revision<input value={f.revision} onChange={(e) => setF({ ...f, revision: e.target.value })} /></label>
        <label>Product line <small>optional</small><select value={f.lineId} onChange={(e) => setF({ ...f, lineId: e.target.value })}><option value="">None</option>{lines.map((l) => <option key={l.id} value={l.id}>{l.name}</option>)}</select></label>
        <label>File <small>kept exactly as named</small><input type="file" onChange={(e) => setFile(e.target.files?.[0] ?? null)} /></label>
      </div>
    </Modal>
  );
}
