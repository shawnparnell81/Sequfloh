import { useCallback, useEffect, useState } from "react";
import { Link, useNavigate, useParams } from "react-router-dom";
import { api } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import { useTabTitle } from "../../lib/tabsContext";
import { InspectionForm, type InspectionDetail } from "../../lib/floor";
import { activeTypesNamed, type WoType } from "../../lib/wo";
import { Modal } from "../../components/Modal";
import { fmtDate } from "../admin/AdminFrame";
import { ATTACHMENT_TYPES, ImportButtons, MB, sendFile } from "../../lib/imports";
import { ChangeHistory } from "../../components/ChangeHistory";
import { isWordDoc } from "../../lib/files";
import { useDropdown } from "../../lib/dropdowns";
import { DueTag } from "../../components/DueTag";
import { PrintButton } from "../../components/RecordBar";
import { AQLS, LEVELS, aqlPlan, type Level } from "../../lib/aql";
import { Loading } from "../../components/Skeleton";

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

function num(v: number | null) { return v == null ? "" : String(v); }
function optNum(v: string) { return v.trim() === "" ? null : Number(v); }

/** The inspection report: type, lot, quantity, sample size, final status, and lines. AQL numbers stay blank until someone types them. */
function InspectionReport({ request: r, canEdit, onSaved, onError }: { request: InspectionDetail; canEdit: boolean; onSaved: () => void; onError: (m: string) => void }) {
  const { can } = useAuth();
  const results = useDropdown("inspection-results");
  const lineResults = useDropdown("characteristic-results");
  const rep = r.report;
  const [f, setF] = useState({
    lot: rep?.lot ?? "", lotSize: num(rep?.lotSize ?? null), sampleSize: num(rep?.sampleSize ?? null),
    accept: num(rep?.acceptNumber ?? null), reject: num(rep?.rejectNumber ?? null), defects: num(rep?.defectsFound ?? null),
    critical: num(rep?.criticalDefects ?? null), major: num(rep?.majorDefects ?? null), minor: num(rep?.minorDefects ?? null),
    result: rep?.result ?? "",
    lines: (rep?.lines ?? []).map((l) => ({ parameter: l.parameter ?? "", specification: l.specification ?? "", actual: l.actual ?? "", result: l.result ?? "" })),
  });
  const [busy, setBusy] = useState(false);
  const [aql, setAql] = useState("");
  const [level, setLevel] = useState<Level>("II");
  const lotForPlan = Number(f.lotSize || r.quantity || 0);
  const plan = aql ? aqlPlan(lotForPlan, aql, level) : null;
  const fillFromPlan = () => { if (plan) setF({ ...f, lotSize: String(lotForPlan), sampleSize: String(Math.min(plan.sampleSize, lotForPlan)), accept: String(plan.accept), reject: String(plan.reject) }); };
  useEffect(() => {
    setF({
      lot: rep?.lot ?? "", lotSize: num(rep?.lotSize ?? null), sampleSize: num(rep?.sampleSize ?? null),
      accept: num(rep?.acceptNumber ?? null), reject: num(rep?.rejectNumber ?? null), defects: num(rep?.defectsFound ?? null),
      critical: num(rep?.criticalDefects ?? null), major: num(rep?.majorDefects ?? null), minor: num(rep?.minorDefects ?? null),
      result: rep?.result ?? "",
      lines: (rep?.lines ?? []).map((l) => ({ parameter: l.parameter ?? "", specification: l.specification ?? "", actual: l.actual ?? "", result: l.result ?? "" })),
    });
  }, [r.id, r.updatedAt]);
  const save = async () => {
    setBusy(true);
    try {
      await api(`/api/inspections/${r.id}/report`, { method: "PUT", body: {
        lot: f.lot.trim() || null, lotSize: optNum(f.lotSize), sampleSize: optNum(f.sampleSize),
        acceptNumber: optNum(f.accept), rejectNumber: optNum(f.reject), defectsFound: optNum(f.defects),
        criticalDefects: optNum(f.critical), majorDefects: optNum(f.major), minorDefects: optNum(f.minor),
        result: f.result || null,
        lines: f.lines.filter((l) => l.parameter || l.specification || l.actual || l.result).map((l) => ({
          parameter: l.parameter.trim() || null, specification: l.specification.trim() || null, actual: l.actual.trim() || null, result: l.result || null,
        })),
      } });
      onSaved();
    } catch (e) { onError((e as Error).message); } finally { setBusy(false); }
  };
  const openNcr = async () => {
    try {
      const n = await api<{ id: string }>(`/api/inspections/${r.id}/ncr`, { method: "POST" });
      window.location.assign(`/m/ncr/${n.id}`);
    } catch (e) { onError((e as Error).message); }
  };
  const setLine = (i: number, patch: Partial<(typeof f.lines)[number]>) => setF({ ...f, lines: f.lines.map((l, j) => j === i ? { ...l, ...patch } : l) });
  return (
    <article className="record print-area">
      <div className="section-label">Inspection report {r.aql && <small>AQL sampling · sample size and accept/reject stay blank until entered or filled from the lookup</small>}</div>
      <div className="fields two">
        <label>Lot <small>typed, optional</small><input value={f.lot} disabled={!canEdit} onChange={(e) => setF({ ...f, lot: e.target.value })} /></label>
        <label>Quantity<b className="mono">{r.quantity ?? "—"}</b></label>
        <label>Sample size<input type="number" min="0" value={f.sampleSize} disabled={!canEdit} onChange={(e) => setF({ ...f, sampleSize: e.target.value })} /></label>
        <label>Final status<select value={f.result} disabled={!canEdit} onChange={(e) => setF({ ...f, result: e.target.value })}><option value="">Not entered</option>{results.map((x) => <option key={x}>{x}</option>)}{f.result && !results.includes(f.result) && <option>{f.result}</option>}</select></label>
        {r.aql && <>
          <label>Lot size<input type="number" min="0" value={f.lotSize} disabled={!canEdit} onChange={(e) => setF({ ...f, lotSize: e.target.value })} /></label>
          <label>Accept number<input type="number" min="0" value={f.accept} disabled={!canEdit} onChange={(e) => setF({ ...f, accept: e.target.value })} /></label>
          <label>Reject number<input type="number" min="0" value={f.reject} disabled={!canEdit} onChange={(e) => setF({ ...f, reject: e.target.value })} /></label>
          <label>Defects found<input type="number" min="0" value={f.defects} disabled={!canEdit} onChange={(e) => setF({ ...f, defects: e.target.value })} /></label>
          <label>Critical <small>optional</small><input type="number" min="0" value={f.critical} disabled={!canEdit} onChange={(e) => setF({ ...f, critical: e.target.value })} /></label>
          <label>Major <small>optional</small><input type="number" min="0" value={f.major} disabled={!canEdit} onChange={(e) => setF({ ...f, major: e.target.value })} /></label>
          <label>Minor <small>optional</small><input type="number" min="0" value={f.minor} disabled={!canEdit} onChange={(e) => setF({ ...f, minor: e.target.value })} /></label>
        </>}
      </div>
      {r.aql && canEdit && (
        <div className="aql-lookup no-print">
          <b>Sample size lookup</b> <small className="muted">Z1.4 / ISO 2859-1, single sampling, normal</small>
          <div className="row">
            <label>Inspection level<select value={level} onChange={(e) => setLevel(e.target.value as Level)}>{LEVELS.map((l) => <option key={l}>{l}</option>)}</select></label>
            <label>AQL<select value={aql} onChange={(e) => setAql(e.target.value)}><option value="">Pick</option>{AQLS.map((a) => <option key={a}>{a}</option>)}</select></label>
            <button type="button" className="btn" disabled={!plan} onClick={fillFromPlan}>Fill sample, accept and reject</button>
          </div>
          {aql && !plan && <p className="muted">Enter a lot size (or a quantity on the request) of 2 or more.</p>}
          {plan && <p>Lot {lotForPlan} · code letter <b>{plan.letter}</b> · sample <b>{plan.inspectAll ? `all ${lotForPlan}` : plan.sampleSize}</b> · accept <b>{plan.accept}</b> · reject <b>{plan.reject}</b>{plan.inspectAll && " · the sample is the whole lot, so inspect every piece"}</p>}
        </div>
      )}
      <table className="grid-table">
        <thead><tr><th>Checked item</th><th>Spec</th><th>Actual</th><th>Result</th><th /></tr></thead>
        <tbody>
          {f.lines.length === 0 && <tr className="static"><td colSpan={5} className="muted">No lines yet.</td></tr>}
          {f.lines.map((l, i) => (
            <tr key={i} className="static">
              <td><input value={l.parameter} disabled={!canEdit} aria-label={`Line ${i + 1} item`} onChange={(e) => setLine(i, { parameter: e.target.value })} /></td>
              <td><input value={l.specification} disabled={!canEdit} aria-label={`Line ${i + 1} spec`} onChange={(e) => setLine(i, { specification: e.target.value })} /></td>
              <td><input value={l.actual} disabled={!canEdit} aria-label={`Line ${i + 1} actual`} onChange={(e) => setLine(i, { actual: e.target.value })} /></td>
              <td><select value={l.result} disabled={!canEdit} aria-label={`Line ${i + 1} result`} onChange={(e) => setLine(i, { result: e.target.value })}><option value=""> </option>{lineResults.map((x) => <option key={x}>{x}</option>)}</select></td>
              <td>{canEdit && <button type="button" className="mini ghost" onClick={() => setF({ ...f, lines: f.lines.filter((_, j) => j !== i) })}>×</button>}</td>
            </tr>
          ))}
        </tbody>
      </table>
      {canEdit && <div className="row no-print">
        <button type="button" className="btn ghost" onClick={() => setF({ ...f, lines: [...f.lines, { parameter: "", specification: "", actual: "", result: "" }] })}>+ Add line</button>
        <button type="button" className="btn primary" disabled={busy} onClick={save}>{busy ? "Saving…" : "Save report"}</button>
      </div>}
      {(can("ncr.create") || r.ncr) && <div className="row no-print">
        {can("ncr.create") && !r.ncr && <button type="button" className="btn" onClick={openNcr}>Raise NCR</button>}
        {r.ncr && <Link className="btn" to={`/m/ncr/${r.ncr.id}`}>{r.ncr.number}</Link>}
      </div>}
    </article>
  );
}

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
  if (!r) return <section className="content">{error ? <div className="error">{error}</div> : <Loading label="Opening request…" />}</section>;

  const openConvert = () => api<WoType[]>("/api/wo-types").then((t) => { const on = activeTypesNamed(t, "Inspection request"); setConvert(on); setTypeId(on[0]?.id ?? ""); }).catch((e) => setError(e.message));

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
          <PrintButton />
          {manage && r.status !== "Cancelled" && r.status !== "Done" && <button className="btn ghost" onClick={() => confirm(`Cancel ${r.number}? It stays on file as Cancelled.`) && act(() => api(`/api/inspections/${r.id}/status`, { method: "POST", body: { status: "Cancelled" } }))}>Cancel request</button>}
          {can("inspections.delete") && <button className="btn ghost danger-text" onClick={() => setDel(true)}>Delete</button>}
        </div>
        <dl className="props">
          <dt>Type</dt><dd>{r.inspectionType ?? "—"}</dd>
          <dt>Part</dt><dd>{r.partNumber ? <><b className="mono">{r.partNumber}</b>{r.partDescription && ` · ${r.partDescription}`}</> : "—"}{r.productLine && <small> · {r.productLine.name}</small>}</dd>
          <dt>Quantity</dt><dd>{r.quantity ?? "—"}</dd>
          {r.requirement && <><dt>Requirement</dt><dd className="pre">{r.requirement}</dd></>}
          <dt>Work instruction</dt><dd>{r.workInstruction ? `${r.workInstruction.number} · ${r.workInstruction.title}` : "—"}</dd>
          <dt>Needed by</dt><dd>{r.requestedDate ? <DueTag item={{ status: r.status, dueDate: r.requestedDate }} /> : "—"}</dd>
          <dt>Project</dt><dd>{r.project ? (can("projects.view") ? <Link to={`/projects/${r.project.id}`}>{r.project.name}</Link> : r.project.name) : "—"}</dd>
          <dt>8D Report</dt><dd>{r.include8D ? "Included" : "No"}</dd>
          <dt>Assigned to</dt><dd>{r.assignedUserName ?? "—"}</dd>
          <dt>Site</dt><dd>{r.siteName ?? "—"}</dd>
          <dt>Requested</dt><dd>{fmtDate(r.createdAt)} · {r.requestedByName}</dd>
          {r.updatedByName && <><dt>Last change</dt><dd>{fmtDate(r.updatedAt)} · {r.updatedByName}</dd></>}
        </dl>
      </article>
      <Attachments id={r.id} />
      <InspectionReport request={r} canEdit={can("inspections.create") || manage} onSaved={load} onError={setError} />
      {editing && <InspectionForm start={r} onClose={() => setEditing(false)} onSaved={() => { setEditing(false); load(); }} />}
      {convert && (
        <Modal title={`Turn ${r.number} into a work order`} onClose={() => setConvert(null)}
          actions={<button className="rb primary" disabled={!typeId} onClick={() => act(async () => { const w = await api<{ id: string }>(`/api/inspections/${r.id}/convert`, { method: "POST", body: { typeId } }); setConvert(null); navigate(`/work-orders/${w.id}`); })}>Create work order</button>}>
          <p className="muted">The part, quantity, work instruction, project, priority, site, assignee and 8D choice carry over.</p>
          {convert.length === 0 && <div className="note-box">No Inspection request work order type is turned on. {can("wo.types") ? "Add it in Admin → Work order types." : "Ask an Admin to turn it on."}</div>}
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
