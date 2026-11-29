import { useCallback, useEffect, useState } from "react";
import { Link, useNavigate, useParams } from "react-router-dom";
import { api, upload } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import { useTabTitle } from "../../lib/tabsContext";
import { kindLabel, type FilledDetail } from "../../lib/forms";
import { fmtSize } from "../../lib/files";
import { openFull } from "../../lib/wo";
import { RecordBar } from "../../components/RecordBar";
import { Modal } from "../../components/Modal";
import { fmtDate } from "../admin/AdminFrame";
import { FormsFrame } from "./FormsFrame";
import { FillDialog, StatusStamp } from "./Shared";
import { SaveCompleted } from "./SaveCompleted";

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
  const [signing, setSigning] = useState<string | null>(null);
  const [whereTo, setWhereTo] = useState(false);
  const [error, setError] = useState("");
  useTabTitle(d ? d.filled.reference ?? d.filled.templateTitle : undefined);
  const load = useCallback(() => api<FilledDetail>(`/api/forms/filled/${id}`).then(setD).catch((e) => setError(e.message)), [id]);
  useEffect(() => { load(); }, [load]);
  if (!d) return <FormsFrame title="Filled Forms">{error ? <div className="error">{error}</div> : <div className="busy">Opening…</div>}</FormsFrame>;
  const f = d.filled;
  const draft = f.status === "Draft";
  const full = () => { if (!openFull(`/view/filled/${f.id}`, `filled-${f.id}`)) setError(BLOCKED); };
  const act = async (fn: () => Promise<unknown>) => { try { await fn(); setError(""); await load(); return true; } catch (e) { setError((e as Error).message); return false; } };
  const post = (verb: string, body?: unknown) => act(() => api(`/api/forms/filled/${f.id}/${verb}`, { method: "POST", body }));
  const replace = (file: File) => act(async () => { const fd = new FormData(); fd.append("file", file); await upload(`/api/forms/filled/${f.id}/version`, fd); });

  return (
    <FormsFrame title="Filled Forms">
      <nav className="crumbs no-print"><Link to="/forms/filled">Filled forms</Link><span><i>/</i><a>{f.reference ?? f.templateTitle}</a></span></nav>
      {error && <div className="error" onClick={() => setError("")}>{error}</div>}
      <article className={`record form-record k-${f.templateKind}`}>
        <div className="record-head">
          <div>
            <div className="record-kind">Filled form · {kindLabel(f.templateKind)} · <StatusStamp status={f.status} /></div>
            <h1 className="record-title">{f.reference ?? f.templateTitle}</h1>
            <div className="record-sub"><Link to={`/forms/${f.templateId}`}>{f.templateTitle}</Link> · <span className="mono">{f.fileName}</span> · version {f.version}</div>
          </div>
          <RecordBar editing={editing} canEdit={can("forms.fill")} canDelete={can("forms.delete")} recordName={`this filled ${f.templateTitle}`}
            onEdit={() => { setReference(f.reference ?? ""); setEditing(true); }}
            onSave={async () => { if (await act(() => api(`/api/forms/filled/${f.id}`, { method: "PUT", body: { reference: reference.trim() || null } }))) setEditing(false); }}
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
            <dt>Submitted</dt><dd>{f.submittedAt ? `${f.submittedByName} · ${fmtDate(f.submittedAt)}` : "—"}</dd>
            <dt>Sign-off</dt><dd>{f.signedOffAt ? <span className="sig">Signed off by {f.signedOffByName} · {fmtDate(f.signedOffAt)}{d.signOffNote && ` — ${d.signOffNote}`}</span> : "—"}</dd>
          </dl>
        )}
        <div className="file-actions no-print">
          <button className="btn primary" onClick={full}>{draft && can("forms.fill") ? "Open and fill full screen ↗" : "Open full screen ↗"}</button>
          <a className="btn" href={`/api/forms/filled/${f.id}/content`}>Download</a>
          {draft && can("forms.fill") && <label className="btn">Upload filled copy<input type="file" hidden accept={`.${f.fileName.split(".").pop()}`} onChange={(e) => e.target.files?.[0] && replace(e.target.files[0])} /></label>}
          {can("forms.fill") && <button className="btn dark" onClick={() => setCopying(true)}>Copy to reuse</button>}
          {draft && can("forms.fill") && <button className="btn approve" onClick={async () => { if (await post("submit")) setWhereTo(true); }}>Submit</button>}
          {f.status === "Submitted" && can("forms.signoff") && <button className="btn approve" onClick={() => setSigning("")}>Sign off</button>}
          {!draft && can("forms.signoff") && <button className="btn ghost" onClick={() => post("reopen")}>Reopen</button>}
        </div>
        <div className="file-actions save-row no-print"><span className="save-label">Completed copy</span>
          <SaveCompleted filledId={f.id} fileName={f.fileName} workOrderNumber={f.workOrderNumber} onSaved={() => load()} />
          {d.savedTo && <span className="muted small">Last saved to Files: <Link to={`/files/file/${d.savedTo.id}`}>{d.savedTo.folderName ?? "Files"} / {d.savedTo.name}</Link></span>}
        </div>
        {!draft && <p className="muted small no-print">This copy is locked while {f.status.toLowerCase()}. Reopen it to make changes.</p>}
      </article>

      <div className="section-label">Saved versions</div>
      <table className="grid-table">
        <thead><tr><th>Version</th><th className="num">Size</th><th>Saved</th><th>Note</th><th /></tr></thead>
        <tbody>{d.versions.map((v) => (
          <tr key={v.number} className="static"><td className="mono b">v{v.number}</td><td className="num mono">{fmtSize(v.size)}</td>
            <td>{fmtDate(v.uploadedAt)}{v.uploadedByName && ` · ${v.uploadedByName}`}</td><td>{v.note}</td>
            <td><a className="mini" href={`/api/forms/filled/${f.id}/content?v=${v.number}`}>Download</a></td></tr>))}</tbody>
      </table>

      {copying && <FillDialog title="Copy to reuse" note={`Starts a new draft with everything filled in on this copy, under the same file name. This copy isn't changed.`} onClose={() => setCopying(false)}
        onGo={async (body) => { const r = await api<{ id: string }>(`/api/forms/filled/${f.id}/copy`, { method: "POST", body }); setCopying(false); navigate(`/forms/filled/${r.id}`); }} />}
      {whereTo && (
        <Modal title="Submitted — where should it be saved?" onClose={() => setWhereTo(false)}
          actions={<button className="rb" onClick={() => setWhereTo(false)}>{f.workOrderId ? `Just keep it on ${f.workOrderNumber}` : "Just keep it in Forms"}</button>}>
          <p>The completed form stays {f.workOrderId ? `linked on ${f.workOrderNumber}` : "with its blank in Forms"}. You can also put a copy where you want it, under the exact name {f.fileName}:</p>
          <div className="file-actions"><SaveCompleted filledId={f.id} fileName={f.fileName} workOrderNumber={f.workOrderNumber} onSaved={() => load()} /></div>
        </Modal>
      )}
      {signing !== null && (
        <Modal title="Sign off" onClose={() => setSigning(null)}
          actions={<button className="rb primary" onClick={async () => { if (await post("signoff", { note: signing.trim() || null })) setSigning(null); }}>Sign off</button>}>
          <label>Note <small>optional</small><textarea rows={3} value={signing} onChange={(e) => setSigning(e.target.value)} autoFocus /></label>
        </Modal>
      )}
    </FormsFrame>
  );
}
