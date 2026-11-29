import { useCallback, useEffect, useState } from "react";
import { Link, useNavigate } from "react-router-dom";
import { api } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import { fmtDay } from "../../lib/dates";
import { statusTone, type DesignRow } from "../../lib/builtForms";
import { Modal } from "../../components/Modal";
import { FormsFrame } from "./FormsFrame";

/** Forms built in TORQ'D: each with its Document ID, current revision and how many records were filled from it. */
export function BuiltForms() {
  const { can } = useAuth();
  const navigate = useNavigate();
  const [rows, setRows] = useState<DesignRow[] | null>(null);
  const [q, setQ] = useState("");
  const [retired, setRetired] = useState(false);
  const [adding, setAdding] = useState(false);
  const [error, setError] = useState("");
  const load = useCallback(() => api<DesignRow[]>(`/api/forms/built?q=${encodeURIComponent(q)}&retired=${retired}`).then(setRows).catch((e) => setError(e.message)), [q, retired]);
  useEffect(() => { const t = setTimeout(load, 150); return () => clearTimeout(t); }, [load]);

  return (
    <FormsFrame title="Built forms" kicker={`${rows?.length ?? 0} form${rows?.length === 1 ? "" : "s"} built in TORQ'D`}
      actions={can("forms.manage") && <button className="btn primary" onClick={() => setAdding(true)}>+ New form</button>}>
      {error && <div className="error" onClick={() => setError("")}>{error}</div>}
      <div className="pm-tools no-print">
        <input type="search" className="pm-search narrow" placeholder="Search title, Document ID or category" value={q} onChange={(e) => setQ(e.target.value)} />
        <label className="inline-check"><input type="checkbox" checked={retired} onChange={(e) => setRetired(e.target.checked)} /> Show retired</label>
      </div>
      {rows && rows.length === 0 ? (
        <div className="drop-empty"><b>{q ? "No forms match" : "No built forms yet"}</b>{can("forms.manage") && !q && <span>Start a new form, or start from one of the built-in templates.</span>}</div>
      ) : rows && (
        <table className="grid-table">
          <thead><tr><th>Document ID</th><th>Title</th><th>Category</th><th>Rev</th><th>Status</th><th>Released</th><th className="num">Records</th></tr></thead>
          <tbody>{rows.map((r) => (
            <tr key={r.id} onClick={() => navigate(`/forms/built/${r.id}`)}>
              <td className="mono b">{r.documentId ?? <span className="muted">—</span>}</td>
              <td><Link to={`/forms/built/${r.id}`}>{r.title}</Link></td>
              <td>{r.category ?? "—"}</td>
              <td className="mono">{r.rev ?? "—"}</td>
              <td><span className={`tag t-${statusTone(r.status)}`}>{r.status}</span></td>
              <td>{r.releasedAt ? `${fmtDay(r.releasedAt)}${r.approvedByName ? ` · ${r.approvedByName}` : ""}` : "—"}</td>
              <td className="num">{r.entries}</td>
            </tr>))}</tbody>
        </table>
      )}
      {adding && <NewDesign onClose={() => setAdding(false)} onMade={(id) => navigate(`/forms/built/${id}`)} />}
    </FormsFrame>
  );
}

export function NewDesign({ libraryKey, title: start, onClose, onMade }: { libraryKey?: string; title?: string; onClose: () => void; onMade: (id: string) => void }) {
  const [f, setF] = useState({ title: start ?? "", documentId: "", category: "", recordPrefix: "" });
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  return (
    <Modal title={libraryKey ? "Start a form from this template" : "New form"} onClose={onClose}
      actions={<button className="rb primary" disabled={busy || !f.title.trim()} onClick={async () => {
        setBusy(true);
        try {
          const r = await api<{ id: string }>("/api/forms/built", { method: "POST", body: { title: f.title, documentId: f.documentId || null, category: f.category || null, recordPrefix: f.recordPrefix || null, description: null, libraryKey: libraryKey ?? null } });
          onMade(r.id);
        } catch (e) { setError((e as Error).message); setBusy(false); }
      }}>{busy ? "Starting…" : "Start and open the designer"}</button>}>
      {error && <div className="error">{error}</div>}
      <div className="fields">
        <label>Title<input value={f.title} onChange={(e) => setF({ ...f, title: e.target.value })} autoFocus /></label>
        <label>Document ID <small>e.g. FRM-QUA-012; can be added before release</small><input className="mono" value={f.documentId} onChange={(e) => setF({ ...f, documentId: e.target.value })} /></label>
        <label>Category <small>optional, your own grouping</small><input value={f.category} onChange={(e) => setF({ ...f, category: e.target.value })} /></label>
        <label>Record number prefix <small>optional, e.g. TRP gives TRP-2026-001; blank uses the Document ID</small><input className="mono" value={f.recordPrefix} onChange={(e) => setF({ ...f, recordPrefix: e.target.value })} /></label>
      </div>
      {libraryKey && <p className="muted">The new form starts as a draft copy of the template. The template itself never changes.</p>}
    </Modal>
  );
}
