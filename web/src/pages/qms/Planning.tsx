import { useCallback, useEffect, useState } from "react";
import { Link, useNavigate, useParams } from "react-router-dom";
import { api } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import { useTabTitle } from "../../lib/tabsContext";
import { Modal } from "../../components/Modal";
import { PrintButton } from "../../components/RecordBar";
import { ChangeHistory } from "../../components/ChangeHistory";
import { Loading } from "../../components/Skeleton";
import { OwnedStrip } from "../../components/Hero";
import { PartPicker } from "../wo/Pickers";
import type { PartPick } from "../../lib/wo";
import { body, day, FieldsForm, Moves, Pill, Props, QmsList, type Field } from "./kit";
import { PlanningForm } from "./PlanningForm";

const strip = [
  { path: "/m/apqp", label: "APQP" }, { path: "/m/ppap", label: "PPAP" },
  { path: "/m/pfmea", label: "PFMEA" }, { path: "/m/control-plans", label: "Control Plans" },
];
const REASONS = ["New part", "Engineering change", "Tooling change", "Supplier change", "Material change", "Process change", "Location change", "Inactive tooling", "Other"];

/** Blank workbooks people can download or add to the Forms library. */
function Templates() {
  return (
    <p className="muted no-print">Blank workbooks: <a href="/api/planning/templates/ppap">PPAP (all 18 elements)</a> · <a href="/api/planning/templates/apqp">APQP</a> ·{" "}
      <a href="/api/planning/templates/pfmea">PFMEA</a> · <a href="/api/planning/templates/control-plan">Control plan</a>. Each one is a working Excel file: yellow cells to fill, formulas, drop-downs, print set up.</p>
  );
}

function useRecord<T>(url: string) {
  const [d, setD] = useState<T | null>(null);
  const [error, setError] = useState("");
  const load = useCallback(() => api<T>(url).then(setD).catch((e) => setError(e.message)), [url]);
  useEffect(() => { load(); }, [load]);
  const act = async (fn: () => Promise<unknown>) => { try { await fn(); setError(""); await load(); } catch (e) { setError((e as Error).message); } };
  return { d, error, setError, load, act };
}

function NewWithPart({ title, url, fields, start, onClose, onSaved }: { title: string; url: string; fields: Field[]; start: Record<string, unknown>; onClose: () => void; onSaved: (id: string) => void }) {
  const [v, setV] = useState(start);
  const [part, setPart] = useState<PartPick | null>(null);
  const [error, setError] = useState("");
  return (
    <Modal wide title={title} onClose={onClose} actions={<button className="rb primary" onClick={async () => {
      try { const r = await api<{ id: string }>(url, { method: "POST", body: { ...body(v), partId: part?.id ?? null, partNumber: part?.partNumber ?? (v.partNumber as string) ?? null } }); onSaved(r.id); }
      catch (e) { setError((e as Error).message); }
    }}>Create</button>}>
      {error && <div className="error">{error}</div>}
      <div className="fields"><label>Part<PartPicker value={part} onPick={setPart} /></label></div>
      <FieldsForm fields={fields} value={v} onChange={setV} />
    </Modal>
  );
}

// ================= APQP =================
type ApqpRow = { id: string; number: string; title: string; partNumber: string | null; customerName: string | null; leadName: string | null; targetLaunch: string | null; status: string };
const apqpFields: Field[] = [
  { key: "number", label: "Number", hint: "blank for the next APQP-year-xxxx", mono: true }, { key: "title", label: "Title" },
  { key: "customerName", label: "Customer" }, { key: "leadName", label: "Project lead" }, { key: "targetLaunch", label: "Target launch", kind: "date" },
  { key: "scope", label: "Scope", kind: "long" },
];

export function ApqpHome() {
  const navigate = useNavigate(); const { can } = useAuth(); const [open, setOpen] = useState(false);
  return (<>
    <QmsList<ApqpRow> title="Product Planning" kicker="APQP projects" endpoint="/api/apqp" extra={<><OwnedStrip items={strip} active="/m/apqp" /><Templates /></>}
      statuses={["Plan and define", "Product design", "Process design", "Validation", "Launch and feedback", "Completed", "Cancelled"]}
      canNew={can("planning.edit")} onNew={() => setOpen(true)} newLabel="+ New APQP project" rowPath={(r) => `/m/apqp/${r.id}`}
      columns={[{ label: "Number", cell: (r) => <b>{r.number}</b>, mono: true }, { label: "Title", cell: (r) => r.title }, { label: "Part", cell: (r) => r.partNumber ?? "—", mono: true },
        { label: "Customer", cell: (r) => r.customerName ?? "—" }, { label: "Lead", cell: (r) => r.leadName ?? "—" }, { label: "Launch", cell: (r) => day(r.targetLaunch) }, { label: "Phase", cell: (r) => <Pill status={r.status} /> }]} />
    {open && <NewWithPart title="New APQP project" url="/api/apqp" fields={apqpFields} start={{}} onClose={() => setOpen(false)} onSaved={(id) => navigate(`/m/apqp/${id}`)} />}
  </>);
}

type ApqpDetail = { project: ApqpRow & Record<string, unknown> & { phase: string }; ppaps: { id: string; number: string; level: number; status: string }[]; pfmeas: { id: string; number: string; revision: string; status: string }[]; plans: { id: string; number: string; phase: string; revision: string; status: string }[]; next: string[] };

export function ApqpRecord() {
  const { id = "" } = useParams(); const navigate = useNavigate(); const { can } = useAuth();
  const { d, error, setError, act } = useRecord<ApqpDetail>(`/api/apqp/${id}`);
  const [edit, setEdit] = useState<Record<string, unknown> | null>(null);
  useTabTitle(d?.project.number);
  if (!d) return <section className="content">{error ? <div className="error">{error}</div> : <Loading />}</section>;
  const p = d.project; const locked = p.phase === "Completed" || p.phase === "Cancelled";
  return (
    <section className="content">
      <nav className="crumbs"><Link to="/m/apqp">APQP</Link><span><i>/</i><a>{p.number}</a></span></nav>
      {error && <div className="error" onClick={() => setError("")}>{error}</div>}
      <article className="record">
        <div className="record-head"><div><div className="record-kind"><Pill status={p.phase} /></div><h1 className="record-title"><span className="mono">{p.number}</span> {p.title}</h1></div>
          <div className="wo-actions no-print">
            {can("planning.edit") && !locked && !edit && <button className="btn" onClick={() => setEdit({ ...p })}>Edit</button>}
            {edit && <><button className="btn primary" onClick={() => act(async () => { await api(`/api/apqp/${id}`, { method: "PUT", body: { ...body(edit), partId: p.partId ?? null } }); setEdit(null); })}>Save</button><button className="btn" onClick={() => setEdit(null)}>Cancel</button></>}
            <a className="btn" href={`/api/apqp/${id}/workbook`}>Download workbook</a><PrintButton />
            {can("planning.delete") && <button className="btn ghost danger-text" onClick={() => confirm(`Delete ${p.number}?`) && act(async () => { await api(`/api/apqp/${id}`, { method: "DELETE" }); navigate("/m/apqp"); })}>Delete</button>}
          </div></div>
        {edit ? <FieldsForm fields={apqpFields} value={edit} onChange={setEdit} /> : <Props fields={[{ key: "partNumber", label: "Part", mono: true }, ...apqpFields.slice(2), { key: "gateNotes", label: "Gate notes", kind: "long" }]} value={p} />}
      </article>
      {can("planning.edit") && <Moves next={d.next} needsReason={["Cancelled"]} disabled={!!edit} onMove={(to, reason) => act(() => api(`/api/apqp/${id}/status`, { method: "POST", body: { status: to, reason } }))} />}
      <p className="muted">Gates: Process design needs a released PFMEA and control plan for the part. Validation needs an approved (or interim) PPAP.</p>
      <PlanningForm kind="apqp" id={id} recordUpdatedAt={String(p.updatedAt ?? "")} onSaved={() => act(async () => undefined)} />
      <div className="section-label">Linked records</div>
      <table className="grid-table"><thead><tr><th>Record</th><th>What</th><th>Status</th></tr></thead><tbody>
        {d.pfmeas.map((x) => <tr key={x.id} onClick={() => navigate(`/m/pfmea/${x.id}`)}><td className="mono">{x.number}</td><td>PFMEA rev {x.revision}</td><td><Pill status={x.status} /></td></tr>)}
        {d.plans.map((x) => <tr key={x.id} onClick={() => navigate(`/m/control-plans/${x.id}`)}><td className="mono">{x.number}</td><td>{x.phase} control plan rev {x.revision}</td><td><Pill status={x.status} /></td></tr>)}
        {d.ppaps.map((x) => <tr key={x.id} onClick={() => navigate(`/m/ppap/${x.id}`)}><td className="mono">{x.number}</td><td>PPAP level {x.level}</td><td><Pill status={x.status} /></td></tr>)}
        {d.pfmeas.length + d.plans.length + d.ppaps.length === 0 && <tr className="static"><td colSpan={3} className="muted">Nothing linked to this part yet.</td></tr>}
      </tbody></table>
      <ChangeHistory type="apqp" id={id} />
    </section>
  );
}

// ================= PPAP =================
type PpapRow = { id: string; number: string; partNumber: string | null; partRevision: string | null; customerName: string | null; level: number; reason: string; status: string; submittedOn: string | null; decisionOn: string | null; done: number; needed: number };
const ppapFields: Field[] = [
  { key: "number", label: "Number", hint: "blank for the next PPAP-year-xxxx", mono: true }, { key: "partRevision", label: "Part revision", mono: true },
  { key: "customerName", label: "Customer" }, { key: "level", label: "Submission level", kind: "select", options: ["1", "2", "3", "4", "5"] },
  { key: "reason", label: "Reason", kind: "select", options: REASONS },
];

export function PpapHome() {
  const navigate = useNavigate(); const { can } = useAuth(); const [open, setOpen] = useState(false);
  return (<>
    <QmsList<PpapRow> title="Product Planning" kicker="PPAP submissions" endpoint="/api/ppap" extra={<><OwnedStrip items={strip} active="/m/ppap" /><Templates /></>}
      statuses={["Draft", "Submitted", "Interim approval", "Approved", "Rejected"]}
      canNew={can("planning.edit")} onNew={() => setOpen(true)} newLabel="+ New PPAP" rowPath={(r) => `/m/ppap/${r.id}`}
      columns={[{ label: "Number", cell: (r) => <b>{r.number}</b>, mono: true }, { label: "Part", cell: (r) => `${r.partNumber ?? ""} ${r.partRevision ?? ""}`, mono: true },
        { label: "Customer", cell: (r) => r.customerName ?? "—" }, { label: "Level", cell: (r) => r.level }, { label: "Reason", cell: (r) => r.reason },
        { label: "Elements", cell: (r) => <b className={r.done === r.needed ? "t-ok" : "t-warn"}>{r.done} / {r.needed}</b> }, { label: "Status", cell: (r) => <Pill status={r.status} /> }]} />
    {open && <NewWithPart title="New PPAP submission" url="/api/ppap" fields={ppapFields} start={{ level: "3", reason: "New part" }} onClose={() => setOpen(false)} onSaved={(id) => navigate(`/m/ppap/${id}`)} />}
  </>);
}

type PpapDetail = { ppap: PpapRow & Record<string, unknown>; next: string[]; elements: { key: string; label: string; required: boolean; done: boolean }[] };

export function PpapRecord() {
  const { id = "" } = useParams(); const navigate = useNavigate(); const { can } = useAuth();
  const { d, error, setError, act } = useRecord<PpapDetail>(`/api/ppap/${id}`);
  const [edit, setEdit] = useState<Record<string, unknown> | null>(null);
  useTabTitle(d?.ppap.number);
  if (!d) return <section className="content">{error ? <div className="error">{error}</div> : <Loading />}</section>;
  const p = d.ppap; const editable = can("planning.edit") && (p.status === "Draft" || p.status === "Interim approval");
  const save = (over: Record<string, unknown>) => act(() => api(`/api/ppap/${id}`, { method: "PUT", body: { ...body({ ...p, level: Number(p.level) }), partId: p.partId ?? null, elementsDone: d.elements.filter((e) => e.done).map((e) => e.key), ...over } }));
  return (
    <section className="content">
      <nav className="crumbs"><Link to="/m/ppap">PPAP</Link><span><i>/</i><a>{p.number}</a></span></nav>
      {error && <div className="error" onClick={() => setError("")}>{error}</div>}
      <article className="record">
        <div className="record-head"><div><div className="record-kind"><Pill status={p.status} /> Level {p.level} · {p.reason}</div><h1 className="record-title"><span className="mono">{p.number}</span> {p.partNumber}</h1></div>
          <div className="wo-actions no-print">
            {editable && !edit && <button className="btn" onClick={() => setEdit({ ...p, level: String(p.level) })}>Edit</button>}
            {edit && <><button className="btn primary" onClick={async () => { await save({ ...body(edit), level: Number(edit.level) }); setEdit(null); }}>Save</button><button className="btn" onClick={() => setEdit(null)}>Cancel</button></>}
            <a className="btn primary" href={`/api/ppap/${id}/workbook`}>Download PPAP workbook</a><PrintButton />
            {can("planning.delete") && p.status !== "Approved" && <button className="btn ghost danger-text" onClick={() => confirm(`Delete ${p.number}?`) && act(async () => { await api(`/api/ppap/${id}`, { method: "DELETE" }); navigate("/m/ppap"); })}>Delete</button>}
          </div></div>
        {edit ? <FieldsForm fields={ppapFields} value={edit} onChange={setEdit} /> : <Props fields={[...ppapFields.slice(1), { key: "submittedOn", label: "Submitted", kind: "date" }, { key: "decisionOn", label: "Customer decision", kind: "date" }, { key: "customerComments", label: "Customer comments", kind: "long" }]} value={p} />}
      </article>
      {(can("planning.edit") || can("planning.approve")) && <Moves next={d.next} needsReason={["Interim approval", "Rejected"]} disabled={!!edit} onMove={(to, reason) => act(() => api(`/api/ppap/${id}/status`, { method: "POST", body: { status: to, reason } }))} />}
      <PlanningForm kind="ppap" id={id} recordUpdatedAt={String(p.updatedAt ?? "")} onSaved={() => act(async () => undefined)} />
      <div className="section-label">The 18 PPAP elements <small className="muted">{d.elements.filter((e) => e.required && e.done).length} of {d.elements.filter((e) => e.required).length} required are done</small></div>
      <table className="grid-table"><thead><tr><th>#</th><th>Element</th><th>At level {p.level}</th><th>Done</th></tr></thead><tbody>
        {d.elements.map((e, i) => (
          <tr key={e.key} className="static"><td>{i + 1}</td><td>{e.label}</td><td>{e.required ? <b>Required</b> : <span className="muted">If the customer asks</span>}</td>
            <td><input type="checkbox" checked={e.done} disabled={!editable} aria-label={`${e.label} done`}
              onChange={(ev) => save({ elementsDone: d.elements.filter((x) => (x.key === e.key ? ev.target.checked : x.done)).map((x) => x.key) })} /></td></tr>
        ))}</tbody></table>
      <p className="muted">The PPAP workbook has a sheet for every element, filled with this part, customer and level, and an index that tracks completion.</p>
      <ChangeHistory type="ppap" id={id} />
    </section>
  );
}
