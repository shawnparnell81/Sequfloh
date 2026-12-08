import { useCallback, useEffect, useState } from "react";
import { Link, useNavigate, useParams } from "react-router-dom";
import { api } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import { useTabTitle } from "../../lib/tabsContext";
import { InspectionForm, type InspectionDetail } from "../../lib/floor";
import type { WoType } from "../../lib/wo";
import { Modal } from "../../components/Modal";
import { fmtDate } from "../admin/AdminFrame";
import { ATTACHMENT_TYPES, ImportButtons, MB, sendFile } from "../../lib/imports";
import { ChangeHistory } from "../../components/ChangeHistory";
import { isWordDoc } from "../../lib/files";

type Attached = { id: string; name: string; size: number; createdAt: string; createdByName: string | null };

/** Files attached to an inspection request (Sequfloh's request attachments). View for anyone who can see the request; Import file / Import folder for whoever can create requests. */
function Attachments({ id }: { id: string }) {
  const { can } = useAuth();
  const [rows, setRows] = useState<Attached[] | null>(null);
  const [error, setError] = useState("");
  const load = useCallback(() => api<Attached[]>(`/api/inspections/${id}/files`).then(setRows).catch((e) => setError(e.message)), [id]);
  useEffect(() => { load(); }, [load]);
  return (
    <>
      <div className="section-label">Attachments <span className="count">{rows?.length ?? 0}</span></div>
      {error && <div className="error">{error}</div>}
      <div className="wo-files">
        {rows && rows.length === 0 && <div className="muted">No files attached.</div>}
        {rows?.map((f) => (
          <div key={f.id} className="wo-file">
            <a className="linkish" href={`/api/inspections/${id}/files/${f.id}?inline=true`} target="_blank" rel="noreferrer">{f.name}</a>
            <small>{f.size < MB ? `${Math.max(1, Math.round(f.size / 1024))} KB` : `${(f.size / MB).toFixed(1)} MB`} · {f.createdByName ?? ""} {fmtDate(f.createdAt)}</small>
            <a className="mini" href={`/api/inspections/${id}/files/${f.id}`}>Download</a>
            {isWordDoc(f.name) && <Link className="mini" to={`/files/file/${f.id}/edit?view=1`}>View</Link>}
          </div>
        ))}
        {(can("inspections.create") || can("inspections.manage")) && <div className="no-print"><ImportButtons accept={ATTACHMENT_TYPES} maxBytes={10 * MB} send={sendFile(`/api/inspections/${id}/files`)} onDone={load} what="file" note="Files are attached to this request under their own names. A file with a name already attached is skipped." /></div>}
      </div>
    </>
  );
}

const STATUSES = ["Open", "In progress", "Done", "Cancelled"];

export function InspectionRecord() {
  const { id } = useParams();
  const navigate = useNavigate();
  const { can } = useAuth();
  const manage = can("inspections.manage");
  const [r, setR] = useState<InspectionDetail | null>(null);
  const [error, setError] = useState("");
  const [editing, setEditing] = useState(false);
  const [people, setPeople] = useState<{ id: string; displayName: string }[]>([]);
  const [convert, setConvert] = useState<WoType[] | null>(null);
  const [typeId, setTypeId] = useState("");
  const [del, setDel] = useState(false);
  useTabTitle(r?.number);
  const load = useCallback(() => api<InspectionDetail>(`/api/inspections/${id}`).then(setR).catch((e) => setError(e.message)), [id]);
  useEffect(() => { load(); }, [load]);
  useEffect(() => { if (manage) api<{ id: string; displayName: string }[]>("/api/wo/people").then(setPeople).catch(() => setPeople([])); }, [manage]);
  const act = async (fn: () => Promise<unknown>) => { try { await fn(); setError(""); await load(); } catch (e) { setError((e as Error).message); } };
  if (!r) return <section className="content">{error ? <div className="error">{error}</div> : <div className="busy">Opening request…</div>}</section>;

  const openConvert = () => api<WoType[]>("/api/wo-types").then((t) => { const on = t.filter((x) => x.isActive); setConvert(on); setTypeId(on.find((x) => x.kind === "standard")?.id ?? on[0]?.id ?? ""); }).catch((e) => setError(e.message));

  return (
    <section className="content wo-record">
      <nav className="crumbs no-print"><Link to="/inspections">Inspection requests</Link><span><i>/</i><a>{r.number}</a></span></nav>
      {error && <div className="error" onClick={() => setError("")}>{error}</div>}
      <article className="record wo-head">
        <div className="record-head">
          <div>
            <div className="record-kind"><span className={`prio p-${r.priority.toLowerCase()}`}>{r.priority}</span> <span className={`wstat s-${r.status.replace(" ", "-").toLowerCase()}`}>{r.status}</span></div>
            <h1 className="record-title mono">{r.number}</h1>
            <div className="record-sub">{r.reason ?? "Inspection request"}</div>
          </div>
        </div>
        <div className="wo-actions no-print">
          {manage && <button className="btn" onClick={() => setEditing(true)}>Edit</button>}
          {manage && !r.workOrderId && can("wo.create") && <button className="btn primary" onClick={openConvert}>Turn into work order</button>}
          {r.workOrderId && <Link className="btn" to={`/work-orders/${r.workOrderId}`}>Open {r.workOrderNumber}</Link>}
          {manage && <select value={r.status} aria-label="Status" onChange={(e) => act(() => api(`/api/inspections/${r.id}/status`, { method: "POST", body: { status: e.target.value } }))}>{STATUSES.map((s) => <option key={s}>{s}</option>)}</select>}
          {manage && <select value={r.assignedUserId ?? ""} aria-label="Assigned to" onChange={(e) => act(() => api(`/api/inspections/${r.id}/assign`, { method: "POST", body: { userId: e.target.value || null } }))}>
            <option value="">Not assigned</option>{people.map((p) => <option key={p.id} value={p.id}>{p.displayName}</option>)}</select>}
          {manage && <button className="btn ghost danger-text" onClick={() => setDel(true)}>Delete</button>}
        </div>
        <dl className="props">
          <dt>Part</dt><dd>{r.partNumber ? <><b className="mono">{r.partNumber}</b>{r.partDescription && ` · ${r.partDescription}`}</> : "—"}</dd>
          <dt>Quantity</dt><dd>{r.quantity ?? "—"}</dd>
          {r.requirement && <><dt>Requirement</dt><dd className="pre">{r.requirement}</dd></>}
          <dt>Work instruction</dt><dd>{r.workInstruction ? `${r.workInstruction.number} · ${r.workInstruction.title}` : "—"}</dd>
          <dt>Requested date</dt><dd>{r.requestedDate ?? "—"}</dd>
          <dt>Project</dt><dd>{r.project ? (can("projects.view") ? <Link to={`/projects/${r.project.id}`}>{r.project.name}</Link> : r.project.name) : "—"}</dd>
          <dt>8D Report</dt><dd>{r.include8D ? "Included" : "No"}</dd>
          <dt>Assigned to</dt><dd>{r.assignedUserName ?? "—"}</dd>
          <dt>Requested</dt><dd>{fmtDate(r.createdAt)} · {r.requestedByName}</dd>
          {r.updatedByName && <><dt>Last change</dt><dd>{fmtDate(r.updatedAt)} · {r.updatedByName}</dd></>}
        </dl>
      </article>
      <Attachments id={r.id} />
      {editing && <InspectionForm start={r} onClose={() => setEditing(false)} onSaved={() => { setEditing(false); load(); }} />}
      {convert && (
        <Modal title={`Turn ${r.number} into a work order`} onClose={() => setConvert(null)}
          actions={<button className="rb primary" disabled={!typeId} onClick={() => act(async () => { const w = await api<{ id: string }>(`/api/inspections/${r.id}/convert`, { method: "POST", body: { typeId } }); setConvert(null); navigate(`/work-orders/${w.id}`); })}>Create work order</button>}>
          <p className="muted">The part, quantity, work instruction, project, priority and 8D choice carry over.</p>
          <div className="fields"><label>Work order type<select value={typeId} onChange={(e) => setTypeId(e.target.value)}>{convert.map((t) => <option key={t.id} value={t.id}>{t.name}</option>)}</select></label></div>
        </Modal>
      )}
      {del && (
        <Modal title={`Delete ${r.number}?`} onClose={() => setDel(false)}
          actions={<button className="rb danger solid" onClick={async () => { try { await api(`/api/inspections/${r.id}`, { method: "DELETE" }); navigate("/inspections"); } catch (e) { setError((e as Error).message); setDel(false); } }}>Delete</button>}>
          <p className="muted">Only this request is removed. A work order made from it stays.</p>
        </Modal>
      )}
      <ChangeHistory type="inspection" id={r.id} />
    </section>
  );
}
