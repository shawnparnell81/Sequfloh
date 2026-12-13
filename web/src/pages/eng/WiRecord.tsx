import { useCallback, useEffect, useState } from "react";
import { Link, useNavigate, useParams } from "react-router-dom";
import { api, upload } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import { useTabTitle } from "../../lib/tabsContext";
import type { Line, WiDetail } from "../../lib/eng";
import { statusTone } from "../../lib/eng";
import { fmtSize } from "../../lib/files";
import { RecordBar } from "../../components/RecordBar";
import { Modal } from "../../components/Modal";
import { fmtDate } from "../admin/AdminFrame";
import { fmtDateTime } from "../../lib/dates";
import { EngFrame } from "./EngFrame";
import { EditApproval } from "../../components/EditApproval";
import { useDropdown } from "../../lib/dropdowns";
import { ChangeHistory } from "../../components/ChangeHistory";
import { ViewWord } from "../../components/ViewWord";
import { isWordDoc } from "../../lib/files";

/** The list's values, plus the record's own value if Admin has since turned it off, so editing never drops it. */
const withCurrent = (list: string[], cur: string) => (cur && !list.includes(cur) ? [...list, cur] : list);

export function WiRecord() {
  const { id } = useParams();
  const navigate = useNavigate();
  const { can } = useAuth();
  const [w, setW] = useState<WiDetail | null>(null);
  const [lines, setLines] = useState<Line[]>([]);
  const types = useDropdown("work-instruction-types");
  const docTypes = useDropdown("document-types");
  const [editing, setEditing] = useState(false);
  const [form, setForm] = useState({ number: "", title: "", productLineId: "", instructionType: "", documentType: "" });
  const [revising, setRevising] = useState(false);
  const [rejecting, setRejecting] = useState<string | null>(null);
  const [error, setError] = useState("");
  const [signing, setSigning] = useState(false);
  useTabTitle(w?.number);
  const load = useCallback(() => api<WiDetail>(`/api/eng/wi/${id}`).then(setW).catch((e) => setError(e.message)), [id]);
  useEffect(() => { load(); api<Line[]>("/api/eng/lines").then(setLines).catch(() => undefined); }, [load]);
  if (!w) return <EngFrame title="Work Instructions">{error && <div className="error">{error}</div>}</EngFrame>;
  const act = async (fn: () => Promise<unknown>) => { try { await fn(); setError(""); await load(); } catch (e) { setError((e as Error).message); } };
  const post = (verb: string, body?: unknown) => act(() => api(`/api/eng/wi/${w.id}/${verb}`, { method: "POST", body }));
  const cur = w.revisions[0];

  return (
    <EngFrame title="Work Instructions">
      <nav className="crumbs no-print"><Link to="/engineering/wi">Work instructions</Link><span><i>/</i><a>{w.number}</a></span></nav>
      {error && <div className="error">{error}</div>}
      <article className="record">
        <div className="record-head">
          <div><div className="record-kind">Work instruction · <span className={`stat t-${statusTone(w.status)}`}>{w.status}</span></div><h1 className="record-title mono">{w.number}</h1><div className="record-sub">{w.title}</div></div>
          <RecordBar editing={editing} canEdit={can("wi.edit")} canDelete={can("wi.delete")} recordName={`work instruction ${w.number} with every revision`}
            onEdit={() => { setForm({ number: w.number, title: w.title, productLineId: w.productLineId ?? "", instructionType: w.instructionType ?? "", documentType: w.documentType ?? "" }); setEditing(true); }}
            onSave={() => act(async () => { await api(`/api/eng/wi/${w.id}`, { method: "PUT", body: { ...form, productLineId: form.productLineId || null, instructionType: form.instructionType || null, documentType: form.documentType || null } }); setEditing(false); })}
            onCancel={() => (editing ? setEditing(false) : navigate("/engineering/wi"))}
            onDelete={async () => { try { await api(`/api/eng/wi/${w.id}`, { method: "DELETE" }); navigate("/engineering/wi"); } catch (e) { setError((e as Error).message); } }} />
        </div>
        {editing ? (
          <div className="fields two">
            <label>Number<input value={form.number} onChange={(e) => setForm({ ...form, number: e.target.value })} /></label>
            <label>Title<input value={form.title} onChange={(e) => setForm({ ...form, title: e.target.value })} /></label>
            <label>Product line<select value={form.productLineId} onChange={(e) => setForm({ ...form, productLineId: e.target.value })}><option value="">None</option>{lines.map((l) => <option key={l.id} value={l.id}>{l.name}</option>)}</select></label>
            <label>Work instruction type<select value={form.instructionType} onChange={(e) => setForm({ ...form, instructionType: e.target.value })}><option value="">Not set</option>{withCurrent(types, form.instructionType).map((t) => <option key={t} value={t}>{t}</option>)}</select></label>
            <label>Document type<select value={form.documentType} onChange={(e) => setForm({ ...form, documentType: e.target.value })}><option value="">Not set</option>{withCurrent(docTypes, form.documentType).map((t) => <option key={t} value={t}>{t}</option>)}</select></label>
          </div>
        ) : (
          <dl className="props">
            <dt>Product line</dt><dd>{w.lineName ?? "—"}</dd>
            <dt>Work instruction type</dt><dd>{w.instructionType ?? "—"}</dd>
            <dt>Document type</dt><dd>{w.documentType ?? "—"}</dd>
            <dt>Current revision</dt><dd className="mono">{cur?.revision} · {cur?.fileName}</dd>
            <dt>Approval</dt><dd>{w.approvedAt ? <span className="sig">Approved by {w.approvedByName} · {fmtDate(w.approvedAt)}</span> : w.status === "In review" ? "Waiting for approval" : "Not approved"}</dd>
            {w.approvedAt && w.approvalSignature && <><dt>Signature</dt><dd><div className="esig"><span className="esig-name">{w.approvalSignature}</span><span className="esig-meta">{w.approvalMeaning} · Rev <b className="mono">{w.approvedRevision}</b> · {fmtDateTime(w.approvedAt)} · password confirmed</span></div></dd></>}
            {w.rejectReason && <><dt>Rejected</dt><dd className="flag">{w.rejectedByName}: {w.rejectReason}</dd></>}
            <dt>Last change</dt><dd>{fmtDate(w.updatedAt)}{w.updatedByName && ` · ${w.updatedByName}`}</dd>
          </dl>
        )}
        <div className="file-actions no-print">
          {cur && <a className="btn primary" href={`/api/eng/wi/revisions/${cur.id}/file`}>Download</a>}
          {cur && <ViewWord name={cur.fileName} to={`/engineering/wi/${w.id}/view`} />}
          {cur && <EditApproval area="work-instructions" subjectType="wi" subjectId={w.id} version={cur.seq} name={w.number} />}
          {can("wi.edit") && w.status !== "Archived" && <button className="btn dark" onClick={() => setRevising(true)}>Revise</button>}
          {can("wi.edit") && w.status === "Draft" && <button className="btn" onClick={() => post("submit")}>Submit for approval</button>}
          {can("wi.approve") && w.status === "In review" && <button className="btn approve" onClick={() => setSigning(true)}>Approve and sign</button>}
          {can("wi.approve") && w.status === "In review" && <button className="btn" onClick={() => setRejecting("")}>Reject</button>}
          {can("wi.edit") && w.status !== "Archived" && <button className="btn ghost" onClick={() => post("archive")}>Archive</button>}
          {can("wi.edit") && w.status === "Archived" && <button className="btn" onClick={() => post("restore")}>Restore</button>}
        </div>
      </article>

      <div className="section-label">Revisions</div>
      <table className="grid-table">
        <thead><tr><th>Rev</th><th>File</th><th className="num">Size</th><th>Added</th><th>What changed</th><th /></tr></thead>
        <tbody>{w.revisions.map((r) => (
          <tr key={r.id} className="static">
            <td className="mono b">{r.revision}{r.id !== cur?.id && <> <span className="stat t-off">Superseded</span></>}</td><td className="mono small">{r.fileName}</td><td className="num mono">{fmtSize(r.size)}</td>
            <td>{fmtDate(r.createdAt)}{r.createdByName && ` · ${r.createdByName}`}</td><td>{r.note}</td>
            <td><a className="mini" href={`/api/eng/wi/revisions/${r.id}/file`}>Download</a>{r.fileName.toLowerCase().endsWith(".pdf") && <> <a className="mini ghost" href={`/api/eng/wi/revisions/${r.id}/file?inline=true`} target="_blank" rel="noreferrer">View</a></>}{isWordDoc(r.fileName) && <> <Link className="mini ghost" to={`/engineering/wi/revisions/${r.id}/view`}>View</Link></>}</td>
          </tr>))}</tbody>
      </table>

      {revising && <WiRevise id={w.id} onClose={() => setRevising(false)} onSaved={async () => { setRevising(false); await load(); }} />}
      {rejecting !== null && (
        <Modal title={`Reject ${w.number}`} onClose={() => setRejecting(null)}
          actions={<button className="rb danger solid" disabled={!rejecting.trim()} onClick={async () => { await post("reject", { reason: rejecting }); setRejecting(null); }}>Reject</button>}>
          <label>Reason<textarea rows={3} value={rejecting} onChange={(e) => setRejecting(e.target.value)} autoFocus /></label>
        </Modal>
      )}
      {signing && <SignApproval w={w} onClose={() => setSigning(false)} onSigned={async () => { setSigning(false); await load(); }} />}
      <ChangeHistory type="work-instruction" id={w.id} />
    </EngFrame>
  );
}

function WiRevise({ id, onClose, onSaved }: { id: string; onClose: () => void; onSaved: () => void }) {
  const [file, setFile] = useState<File | null>(null);
  const [revision, setRevision] = useState("");
  const [note, setNote] = useState("");
  const [error, setError] = useState("");
  const send = async () => {
    try {
      const f = new FormData(); f.append("file", file!); f.append("revision", revision); f.append("note", note);
      await upload(`/api/eng/wi/${id}/revisions`, f);
      onSaved();
    } catch (e) { setError((e as Error).message); }
  };
  return (
    <Modal title="Revise work instruction" onClose={onClose} actions={<button className="rb primary" disabled={!file || !revision.trim()} onClick={send}>Add revision</button>}>
      {error && <div className="error">{error}</div>}
      <div className="fields">
        <label>File <small>kept exactly as named</small><input type="file" onChange={(e) => setFile(e.target.files?.[0] ?? null)} /></label>
        <label>Revision<input value={revision} onChange={(e) => setRevision(e.target.value)} /></label>
        <label>What changed <small>optional</small><textarea rows={2} maxLength={400} value={note} onChange={(e) => setNote(e.target.value)} placeholder="e.g. Added torque step 4" /></label>
      </div>
      <p className="muted">A new revision goes back to Draft and needs approval again. Earlier revisions show as Superseded.</p>
    </Modal>
  );
}

/** Electronic signature: password again, the approver's name typed as the signature, and what the signature means. */
function SignApproval({ w, onClose, onSigned }: { w: WiDetail; onClose: () => void; onSigned: () => void }) {
  const { state } = useAuth();
  const myName = state.status === "signedIn" ? state.me.displayName : "";
  const [password, setPassword] = useState("");
  const [signature, setSignature] = useState("");
  const [meaning, setMeaning] = useState("Approved for release");
  const [meanings, setMeanings] = useState(["Approved for release", "Reviewed and approved", "Approved by quality"]);
  useEffect(() => {
    api<{ more?: { approvalStatement?: string } }>("/api/settings").then((s) => {
      const statement = (s.more?.approvalStatement || "Approved for release").trim() || "Approved for release";
      setMeaning(statement);
      setMeanings((cur) => cur.includes(statement) ? cur : [statement, ...cur]);
    }).catch(() => undefined);
  }, []);
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  const cur = w.revisions[0];
  const sign = async () => {
    setBusy(true);
    try { await api(`/api/eng/wi/${w.id}/approve`, { method: "POST", body: { password, signature, meaning } }); onSigned(); }
    catch (e) { setError((e as Error).message); }
    setBusy(false);
  };
  return (
    <Modal title={`Approve and sign ${w.number} Rev ${cur?.revision ?? ""}`} onClose={onClose}
      actions={<button className="rb primary" disabled={busy || !password || !signature.trim()} onClick={sign}>{busy ? "Signing…" : "Sign and approve"}</button>}>
      {error && <div className="error">{error}</div>}
      <p className="hint">Your signature is recorded with your name, the time, this revision and what it means. A new revision needs a new signature.</p>
      <label>Meaning<select value={meaning} onChange={(e) => setMeaning(e.target.value)}>{meanings.map((m) => <option key={m}>{m}</option>)}</select></label>
      <label>Type your full name to sign <small>{myName}</small><input value={signature} autoComplete="off" onChange={(e) => setSignature(e.target.value)} className="esig-in" /></label>
      <label>Your password<input type="password" autoComplete="current-password" value={password} onChange={(e) => setPassword(e.target.value)} /></label>
    </Modal>
  );
}
