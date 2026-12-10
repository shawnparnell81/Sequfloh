import { useCallback, useEffect, useState } from "react";
import { Link, useNavigate, useParams } from "react-router-dom";
import { api, upload } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import { useTabTitle } from "../../lib/tabsContext";
import { FORM_KINDS, assignable, kindLabel, type FormDetail } from "../../lib/forms";
import { fmtSize, typeBadge } from "../../lib/files";
import { openFull } from "../../lib/wo";
import { RecordBar } from "../../components/RecordBar";
import { Modal } from "../../components/Modal";
import { fmtDate } from "../admin/AdminFrame";
import { FormsFrame } from "./FormsFrame";
import { FillDialog } from "./Shared";
import { ChangeHistory } from "../../components/ChangeHistory";
import { Loading } from "../../components/Skeleton";

const BLOCKED = "Your browser blocked the new window. Allow pop-ups for TORQ'D and click again.";

/** One blank form: its details, versions, the filled copies saved alongside it, and where it's assigned. */
export function FormRecord() {
  const { id } = useParams();
  const navigate = useNavigate();
  const { can } = useAuth();
  const [d, setD] = useState<FormDetail | null>(null);
  const [editing, setEditing] = useState(false);
  const [f, setF] = useState({ title: "", kind: "general", category: "", description: "", isRetired: false });
  const [filling, setFilling] = useState(false);
  const [versioning, setVersioning] = useState(false);
  const [error, setError] = useState("");
  useTabTitle(d?.template.title);
  const load = useCallback(() => api<FormDetail>(`/api/forms/${id}`).then(setD).catch((e) => setError(e.message)), [id]);
  useEffect(() => { load(); }, [load]);
  if (!d) return <FormsFrame title="Forms Library">{error ? <div className="error">{error}</div> : <Loading label="Opening…" />}</FormsFrame>;
  const t = d.template;
  const b = typeBadge(t.extension);
  const full = (path: string, name: string) => { if (!openFull(path, name)) setError(BLOCKED); };
  const save = async () => {
    try { await api(`/api/forms/${t.id}`, { method: "PUT", body: { ...f, category: f.category || null, description: f.description || null } }); setEditing(false); setError(""); await load(); }
    catch (e) { setError((e as Error).message); }
  };

  return (
    <FormsFrame title="Forms Library">
      <nav className="crumbs no-print"><Link to="/forms">Blank forms</Link><span><i>/</i><a>{t.title}</a></span></nav>
      {error && <div className="error" onClick={() => setError("")}>{error}</div>}
      <article className={`record form-record k-${t.kind}`}>
        <div className="record-head">
          <div>
            <div className="record-kind">Blank form · <span className="fsheet-kind inline">{kindLabel(t.kind)}</span>{t.isRetired && <span className="flag"> Retired</span>}</div>
            <h1 className="record-title">{t.title}</h1>
            <div className="record-sub"><span className={`ftype ${b.tone}`}>{b.label}</span> <span className="mono">{t.fileName}</span> · version {t.version} · {fmtSize(t.size)}</div>
          </div>
          <RecordBar editing={editing} canEdit={can("forms.manage")} canDelete={can("forms.manage") && t.filledCount === 0}
            recordName={`blank form ${t.title}`}
            onEdit={() => { setF({ title: t.title, kind: t.kind, category: t.category ?? "", description: d.description ?? "", isRetired: t.isRetired }); setEditing(true); }}
            onSave={save} onCancel={() => (editing ? setEditing(false) : navigate("/forms"))}
            onDelete={async () => { try { await api(`/api/forms/${t.id}`, { method: "DELETE" }); navigate("/forms"); } catch (e) { setError((e as Error).message); } }} />
        </div>
        {editing ? (
          <div className="fields two">
            <label>Title<input value={f.title} onChange={(e) => setF({ ...f, title: e.target.value })} /></label>
            <label>For<select value={f.kind} onChange={(e) => setF({ ...f, kind: e.target.value })}>{FORM_KINDS.map(([k, l]) => <option key={k} value={k}>{l}</option>)}</select></label>
            <label>Category<input value={f.category} onChange={(e) => setF({ ...f, category: e.target.value })} /></label>
            <label>Description<input value={f.description} onChange={(e) => setF({ ...f, description: e.target.value })} /></label>
            <label className="switch-row span2"><input type="checkbox" checked={f.isRetired} onChange={(e) => setF({ ...f, isRetired: e.target.checked })} /><span className="switch" aria-hidden /><span><b>Retired</b><small>Hidden from the library and dropdowns; filled copies keep their blank.</small></span></label>
          </div>
        ) : (
          <dl className="props">
            <dt>Category</dt><dd>{t.category ?? "—"}</dd>
            <dt>Description</dt><dd>{d.description ?? "—"}</dd>
            <dt>Product lines</dt><dd>{!assignable(t.kind) ? <span className="muted">This kind of form isn't assigned to product lines.</span>
              : d.assignedLines.length ? d.assignedLines.map((l) => <span key={l.id} className="line-chip" title={`Assigned by ${l.assignedByName ?? "—"} · ${fmtDate(l.assignedAt)}`}>{l.name}</span>)
                : <span className="muted">Not assigned. <Link to={`/forms/assign/${t.kind === "development" ? "development" : "validation"}`}>Assign it to product lines</Link></span>}</dd>
            <dt>Last change</dt><dd>{fmtDate(t.updatedAt)}{t.updatedByName && ` · ${t.updatedByName}`}</dd>
          </dl>
        )}
        <div className="file-actions no-print">
          {can("forms.fill") && !t.isRetired && <button className="btn primary" onClick={() => setFilling(true)}>Fill a new copy</button>}
          <button className="btn dark" onClick={() => full(`/view/form/${t.id}`, `blank-${t.id}`)}>{can("forms.manage") ? "Open blank full screen ↗" : "View blank full screen ↗"}</button>
          <a className="btn" href={`/api/forms/${t.id}/content`}>Download blank</a>
          {can("forms.manage") && <button className="btn" onClick={() => setVersioning(true)}>Upload new version</button>}
        </div>
        <p className="muted small no-print">Filling always makes a copy under the blank's exact name. The blank only changes when someone with permission adds a new version.</p>
      </article>

      <div className="section-label">Filled copies · saved alongside this blank <span className="count">{d.filled.length}</span></div>
      {d.filled.length === 0 ? <div className="muted">No filled copies yet.</div> : (
        <table className="grid-table">
          <thead><tr><th>Reference</th><th>Work order</th><th>Version</th><th>From blank</th><th>Last saved</th></tr></thead>
          <tbody>{d.filled.map((x) => (
            <tr key={x.id} onClick={() => navigate(`/forms/filled/${x.id}`)}>
              <td className="b"><Link to={`/forms/filled/${x.id}`}>{x.reference ?? <span className="muted">No reference</span>}</Link></td>
              <td className="mono">{x.workOrderNumber ?? "—"}</td><td className="mono">v{x.version}</td><td className="mono">v{x.templateVersion}</td>
              <td>{fmtDate(x.updatedAt)}{x.updatedByName && ` · ${x.updatedByName}`}</td>
            </tr>))}</tbody>
        </table>
      )}

      <div className="section-label">Versions of the blank</div>
      <table className="grid-table">
        <thead><tr><th>Version</th><th className="num">Size</th><th>Added</th><th>Note</th><th /></tr></thead>
        <tbody>{d.versions.map((v) => (
          <tr key={v.number} className="static"><td className="mono b">v{v.number}</td><td className="num mono">{fmtSize(v.size)}</td>
            <td>{fmtDate(v.uploadedAt)}{v.uploadedByName && ` · ${v.uploadedByName}`}</td><td>{v.note}</td>
            <td><a className="mini" href={`/api/forms/${t.id}/content?v=${v.number}`}>Download</a></td></tr>))}</tbody>
      </table>

      {filling && <FillDialog title={`Fill ${t.title}`} fileName={t.fileName} note="The blank isn't touched. The filled copy opens full screen." onClose={() => setFilling(false)}
        onGo={async (body) => { const r = await api<{ id: string }>(`/api/forms/${t.id}/fill`, { method: "POST", body }); setFilling(false); full(`/view/filled/${r.id}`, `filled-${r.id}`); navigate(`/forms/filled/${r.id}`); }} />}
      {versioning && <NewVersion id={t.id} ext={t.extension} name={t.fileName} onClose={() => setVersioning(false)} onSaved={async () => { setVersioning(false); await load(); }} />}
      <ChangeHistory type="form" id={t.id} />
    </FormsFrame>
  );
}

function NewVersion({ id, ext, name, onClose, onSaved }: { id: string; ext: string; name: string; onClose: () => void; onSaved: () => void }) {
  const [file, setFile] = useState<File | null>(null);
  const [error, setError] = useState("");
  return (
    <Modal title="Upload new version of the blank" onClose={onClose}
      actions={<button className="rb primary" disabled={!file} onClick={async () => { try { const fd = new FormData(); fd.append("file", file!); await upload(`/api/forms/${id}/version`, fd); onSaved(); } catch (e) { setError((e as Error).message); } }}>Add version</button>}>
      {error && <div className="error">{error}</div>}
      <label>File <small>a .{ext} file; it stays named {name}</small><input type="file" accept={`.${ext}`} onChange={(e) => setFile(e.target.files?.[0] ?? null)} /></label>
      <p className="muted">Filled copies already started keep the version they began from.</p>
    </Modal>
  );
}
