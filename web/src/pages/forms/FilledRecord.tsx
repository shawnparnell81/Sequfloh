import { useCallback, useEffect, useState } from "react";
import { Link, useNavigate, useParams } from "react-router-dom";
import { api, ApiError, upload } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import { useTabTitle } from "../../lib/tabsContext";
import { kindLabel, locksOnComplete, type FilledDetail } from "../../lib/forms";
import { fmtSize } from "../../lib/files";
import { openFull } from "../../lib/wo";
import { RecordBar } from "../../components/RecordBar";
import { fmtDate } from "../admin/AdminFrame";
import { FormsFrame } from "./FormsFrame";
import { FillDialog } from "./Shared";
import { SaveCompleted } from "./SaveCompleted";
import { ChangeHistory } from "../../components/ChangeHistory";
import { Loading } from "../../components/Skeleton";

const BLOCKED = "Your browser blocked the new window. Allow pop-ups for TORQ'D and click again.";

/** One filled copy: open it full screen, copy to reuse, submit, sign off, reopen, edit its reference, delete. */
export function FilledRecord() {
  const { id } = useParams();
  const navigate = useNavigate();
  const { can } = useAuth();
  const [d, setD] = useState<FilledDetail | null>(null);
  const [editing, setEditing] = useState(false);
  const [reference, setReference] = useState("");
  const [copying, setCopying] = useState(false);
  const [completing, setCompleting] = useState(false);
  const [error, setError] = useState("");
  const [stale, setStale] = useState(false);
  useTabTitle(d ? d.filled.reference ?? d.filled.templateTitle : undefined);
  const load = useCallback(() => api<FilledDetail>(`/api/forms/filled/${id}`).then((x) => { setD(x); setStale(false); }).catch((e) => setError(e.message)), [id]);
  useEffect(() => { load(); }, [load]);
  if (!d) return <FormsFrame title="Filled Forms">{error ? <div className="error">{error}</div> : <Loading label="Opening…" />}</FormsFrame>;
  const f = d.filled;
  const locked = !!f.lockedAt;
  const draft = f.status === "Draft" && !locked;
  const full = () => { if (!openFull(`/view/filled/${f.id}`, `filled-${f.id}`)) setError(BLOCKED); };
  const act = async (fn: () => Promise<unknown>) => {
    try { await fn(); setError(""); setStale(false); await load(); return true; }
    catch (e) {
      if (e instanceof ApiError && e.status === 409 && e.message === "Someone saved this form since you opened it. Reload to see their changes.") {
        setStale(true); setError(e.message); return false;
      }
      setError((e as Error).message); return false;
    }
  };
  const replace = (file: File) => act(async () => { const fd = new FormData(); fd.append("file", file); await upload(`/api/forms/filled/${f.id}/version`, fd); });

  return (
    <FormsFrame title="Filled Forms">
      <nav className="crumbs no-print"><Link to="/forms/filled">Filled forms</Link><span><i>/</i><a>{f.reference ?? f.templateTitle}</a></span></nav>
      {error && <div className="error">{error}{stale && <button type="button" className="btn" style={{ marginLeft: "0.75rem" }} onClick={() => { setError(""); load(); }}>Reload</button>}</div>}
      <article className={`record form-record k-${f.templateKind}`}>
        <div className="record-head">
          <div>
            <div className="record-kind">Filled form · {kindLabel(f.templateKind)}{locked && <> · <span className="tag t-warn">Locked, completed record</span></>}</div>
            <h1 className="record-title">{f.reference ?? f.templateTitle}</h1>
            <div className="record-sub"><Link to={`/forms/${f.templateId}`}>{f.templateTitle}</Link> · <span className="mono">{f.fileName}</span> · version {f.version}</div>
          </div>
          <RecordBar locked={locked} editing={editing} canEdit={can("forms.filled.edit")} canDelete={can("forms.delete")} recordName={`this filled ${f.templateTitle}`}
            onEdit={() => { setReference(f.reference ?? ""); setEditing(true); }}
            onSave={async () => { if (await act(() => api(`/api/forms/filled/${f.id}`, { method: "PUT", body: { reference: reference.trim() || null, updatedAt: f.updatedAt } }))) setEditing(false); }}
            onCancel={() => (editing ? setEditing(false) : navigate("/forms/filled"))}
            onDelete={async () => { try { await api(`/api/forms/filled/${f.id}`, { method: "DELETE" }); navigate("/forms/filled"); } catch (e) { setError((e as Error).message); } }} />
        </div>
        {editing ? (
          <div className="fields"><label>Reference <small>a lot, serial or date — whatever you call this copy</small><input value={reference} onChange={(e) => setReference(e.target.value)} autoFocus /></label></div>
        ) : (
          <dl className="props">
            <dt>Work order</dt><dd>{f.workOrderId ? <Link className="mono" to={`/work-orders/${f.workOrderId}`}>{f.workOrderNumber}</Link> : "—"}</dd>
            <dt>Started from</dt><dd>{d.copiedFrom ? <>Copy of <Link to={`/forms/filled/${d.copiedFrom.id}`}>{d.copiedFrom.reference ?? "another filled copy"}</Link></> : `Blank, version ${f.templateVersion}`}</dd>
            <dt>Started</dt><dd>{fmtDate(f.createdAt)}{f.createdByName && ` · ${f.createdByName}`}</dd>
          </dl>
        )}
        <div className="file-actions no-print">
          <button className="btn primary" onClick={full}>{draft && can("forms.filled.edit") ? "Open and fill full screen ↗" : "Open full screen ↗"}</button>
          <a className="btn" href={`/api/forms/filled/${f.id}/content`}>Download</a>
          {draft && can("forms.filled.edit") && <label className="btn">Upload filled copy<input type="file" hidden accept={`.${f.fileName.split(".").pop()}`} onChange={(e) => e.target.files?.[0] && replace(e.target.files[0])} /></label>}
          {can("forms.fill") && <button className="btn dark" onClick={() => setCopying(true)}>Copy to reuse</button>}
          {draft && locksOnComplete(f.templateKind) && (can("forms.fill") || can("wo.work")) && <button className="btn primary" onClick={() => setCompleting(true)}>Mark complete</button>}
        </div>
        <div className="file-actions save-row no-print"><span className="save-label">Completed copy</span>
          <SaveCompleted filledId={f.id} fileName={f.fileName} workOrderNumber={f.workOrderNumber} onSaved={() => load()} />
          {d.savedTo && <span className="muted small">Last saved to Files: <Link to={`/files/file/${d.savedTo.id}`}>{d.savedTo.folderName ?? "Files"} / {d.savedTo.name}</Link></span>}
        </div>
      </article>

      <div className="section-label">Saved versions</div>
      <table className="grid-table">
        <thead><tr><th>Version</th><th className="num">Size</th><th>Saved</th><th>Note</th><th /></tr></thead>
        <tbody>{d.versions.map((v) => (
          <tr key={v.number} className="static"><td className="mono b">v{v.number}</td><td className="num mono">{fmtSize(v.size)}</td>
            <td>{fmtDate(v.uploadedAt)}{v.uploadedByName && ` · ${v.uploadedByName}`}</td><td>{v.note}</td>
            <td><a className="mini" href={`/api/forms/filled/${f.id}/content?v=${v.number}`}>Download</a></td></tr>))}</tbody>
      </table>

      {copying && <FillDialog title="Copy to reuse" note={`Starts a new copy with everything filled in on this copy, under the same file name. This copy isn't changed.`} onClose={() => setCopying(false)}
        onGo={async (body) => { const r = await api<{ id: string }>(`/api/forms/filled/${f.id}/copy`, { method: "POST", body: { workOrderId: body.workOrderId, reference: body.reference } }); setCopying(false); navigate(`/forms/filled/${r.id}`); }} />}
      {completing && (
        <div className="modal-back" onClick={() => setCompleting(false)}>
          <div className="modal" role="dialog" aria-modal onClick={(e) => e.stopPropagation()}>
            <h2>Mark this form complete?</h2>
            <p>Once it is complete it is locked for everyone, Admin included. It can't be edited, saved over, deleted, cancelled, moved or renamed, and there is no unlock. You can still view, print, download and copy it to start a new one.</p>
            <div className="modal-actions">
              <button className="rb" onClick={() => setCompleting(false)}>Not yet</button>
              <button className="rb primary" onClick={async () => { setCompleting(false); await act(() => api(`/api/forms/filled/${f.id}/submit`, { method: "POST" })); }}>Mark complete and lock</button>
            </div>
          </div>
        </div>
      )}
      <ChangeHistory type="filled-form" id={f.id} />
    </FormsFrame>
  );
}
