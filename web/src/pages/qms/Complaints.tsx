import { useCallback, useEffect, useState } from "react";
import { Link, useNavigate, useParams } from "react-router-dom";
import { api } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import { useTabTitle } from "../../lib/tabsContext";
import { Modal } from "../../components/Modal";
import { PrintButton } from "../../components/RecordBar";
import { ChangeHistory } from "../../components/ChangeHistory";
import { Loading } from "../../components/Skeleton";
import { PartPicker } from "../wo/Pickers";
import type { PartPick } from "../../lib/wo";
import { body, day, FieldsForm, isLate, Moves, Pill, Props, QmsList, type Field } from "./kit";

type Row = { id: string; number: string; title: string; customerName: string | null; category: string; severity: string; safetyRelated: boolean; partNumber: string | null; receivedOn: string; responseDue: string | null; status: string };
type Detail = { complaint: Row & Record<string, unknown>; ncr: { id: string; number: string; status: string } | null; capa: { id: string; number: string; status: string } | null; next: string[] };

const CATEGORIES = ["Warranty claim", "Field failure", "Fitment", "Noise / vibration", "Cosmetic", "Performance", "Packaging / labeling", "Documentation", "Safety"];
const SEVERITIES = ["Minor", "Major", "Critical"];

const fields: Field[] = [
  { key: "number", label: "Number", hint: "blank for the next CC-year-xxxx", mono: true },
  { key: "title", label: "Title" },
  { key: "customerName", label: "Customer" },
  { key: "customerReference", label: "Customer reference / claim #" },
  { key: "category", label: "Category", kind: "select", options: CATEGORIES },
  { key: "severity", label: "Severity", kind: "select", options: SEVERITIES, hint: "safety is always critical" },
  { key: "receivedOn", label: "Received", kind: "date" },
  { key: "responseDue", label: "Response due", kind: "date", hint: "blank: 1, 5 or 10 days by severity" },
  { key: "lotOrDateCode", label: "Lot / date code", mono: true },
  { key: "quantityAffected", label: "Quantity affected", kind: "number" },
  { key: "claimAmount", label: "Claim amount", kind: "number" },
  { key: "vehicleInfo", label: "Vehicle (VIN, make, model, mileage)" },
  { key: "safetyRelated", label: "Safety related", kind: "bool" },
  { key: "regulatoryReportable", label: "Regulatory reportable (NHTSA / TREAD)", kind: "bool" },
  { key: "description", label: "What the customer reported", kind: "long" },
  { key: "containment", label: "Containment", kind: "long" },
  { key: "rootCause", label: "Root cause", kind: "long" },
  { key: "response", label: "Response to the customer", kind: "long" },
  { key: "regulatoryNotes", label: "Regulatory notes", kind: "long" },
];

export function ComplaintsHome() {
  const navigate = useNavigate();
  const { can } = useAuth();
  const [open, setOpen] = useState(false);
  return (
    <>
      <QmsList<Row> title="Customer Complaints" kicker="Complaints and warranty claims" endpoint="/api/complaints"
        statuses={["Received", "Investigating", "Responded", "Closed", "Rejected", "overdue"]}
        canNew={can("complaints.edit")} onNew={() => setOpen(true)} newLabel="+ Log complaint" rowPath={(r) => `/m/complaints/${r.id}`}
        columns={[
          { label: "Number", cell: (r) => <b>{r.number}</b>, mono: true },
          { label: "Title", cell: (r) => <>{r.safetyRelated && <span className="qms-pill t-bad">Safety</span>} {r.title}</> },
          { label: "Customer", cell: (r) => r.customerName ?? "—" },
          { label: "Category", cell: (r) => r.category },
          { label: "Severity", cell: (r) => r.severity },
          { label: "Part", cell: (r) => r.partNumber ?? "—", mono: true },
          { label: "Response due", cell: (r) => <span className={isLate(r.responseDue, !["Received", "Investigating"].includes(r.status)) ? "late" : undefined}>{day(r.responseDue)}</span> },
          { label: "Status", cell: (r) => <Pill status={r.status} /> },
        ]} />
      {open && <ComplaintForm onClose={() => setOpen(false)} onSaved={(id) => navigate(`/m/complaints/${id}`)} />}
    </>
  );
}

function ComplaintForm({ onClose, onSaved }: { onClose: () => void; onSaved: (id: string) => void }) {
  const [v, setV] = useState<Record<string, unknown>>({ category: "Warranty claim", severity: "Minor", receivedOn: new Date().toISOString().slice(0, 10) });
  const [part, setPart] = useState<PartPick | null>(null);
  const [error, setError] = useState("");
  const save = async () => {
    try { const r = await api<{ id: string }>("/api/complaints", { method: "POST", body: { ...body(v), partId: part?.id ?? null, partNumber: part?.partNumber ?? null } }); onSaved(r.id); }
    catch (e) { setError((e as Error).message); }
  };
  return (
    <Modal wide title="Log complaint" onClose={onClose} actions={<button className="rb primary" onClick={save}>Save</button>}>
      {error && <div className="error">{error}</div>}
      <FieldsForm fields={fields.slice(0, 15)} value={v} onChange={setV} />
      <div className="fields"><label>Part <small>optional</small><PartPicker value={part} onPick={setPart} /></label></div>
    </Modal>
  );
}

export function ComplaintRecord() {
  const { id = "" } = useParams();
  const navigate = useNavigate();
  const { can } = useAuth();
  const [d, setD] = useState<Detail | null>(null);
  const [edit, setEdit] = useState<Record<string, unknown> | null>(null);
  const [error, setError] = useState("");
  useTabTitle(d?.complaint.number);
  const load = useCallback(() => api<Detail>(`/api/complaints/${id}`).then(setD).catch((e) => setError(e.message)), [id]);
  useEffect(() => { load(); }, [load]);
  const act = async (fn: () => Promise<unknown>) => { try { await fn(); setError(""); await load(); } catch (e) { setError((e as Error).message); } };
  if (!d) return <section className="content">{error ? <div className="error">{error}</div> : <Loading label="Opening complaint…" />}</section>;
  const c = d.complaint;
  const locked = c.status === "Closed" || c.status === "Rejected";
  return (
    <section className="content">
      <nav className="crumbs"><Link to="/m/complaints">Complaints</Link><span><i>/</i><a>{c.number}</a></span></nav>
      {error && <div className="error" onClick={() => setError("")}>{error}</div>}
      <article className="record">
        <div className="record-head">
          <div><div className="record-kind"><Pill status={c.status} /> {c.category} · {c.severity}{c.safetyRelated && <> · <b className="t-bad">Safety</b></>}</div>
            <h1 className="record-title"><span className="mono">{c.number}</span> {c.title}</h1></div>
          <div className="wo-actions no-print">
            {can("complaints.edit") && !locked && !edit && <button className="btn" onClick={() => setEdit({ ...c })}>Edit</button>}
            {edit && <><button className="btn primary" onClick={() => act(async () => { await api(`/api/complaints/${id}`, { method: "PUT", body: body(edit) }); setEdit(null); })}>Save</button><button className="btn" onClick={() => setEdit(null)}>Cancel</button></>}
            {!c.capaId && can("capa.edit") && <button className="btn" onClick={() => act(async () => { const r = await api<{ id: string }>(`/api/complaints/${id}/capa`, { method: "POST" }); navigate(`/m/capa/${r.id}`); })}>Open CAPA</button>}
            {!d.ncr && can("ncr.create") && <button className="btn" onClick={() => act(async () => { const r = await api<{ id: string }>(`/api/complaints/${id}/ncr`, { method: "POST" }); navigate(`/m/ncr/${r.id}`); })}>Raise NCR</button>}
            <PrintButton />
            {can("complaints.delete") && <button className="btn ghost danger-text" onClick={() => confirm(`Delete ${c.number}? This can't be undone.`) && act(async () => { await api(`/api/complaints/${id}`, { method: "DELETE" }); navigate("/m/complaints"); })}>Delete</button>}
          </div>
        </div>
        {edit ? <FieldsForm fields={fields} value={edit} onChange={setEdit} /> : <Props fields={[...fields.slice(2), { key: "partNumber", label: "Part", mono: true }, { key: "respondedOn", label: "Responded", kind: "date" }]} value={c} />}
        <dl className="props">
          <dt>NCR</dt><dd>{d.ncr ? <Link to={`/m/ncr/${d.ncr.id}`}>{d.ncr.number}</Link> : "—"}</dd>
          <dt>CAPA</dt><dd>{d.capa ? <Link to={`/m/capa/${d.capa.id}`}>{d.capa.number}</Link> : "—"} {d.capa && <Pill status={d.capa.status} />}</dd>
          {c.erpReference ? <><dt>NetSuite RMA</dt><dd className="mono">{String(c.erpReference)}</dd></> : null}
        </dl>
      </article>
      {(can("complaints.edit") || can("complaints.close")) && <Moves next={d.next} needsReason={["Rejected"]} disabled={!!edit} onMove={(to, reason) => act(() => api(`/api/complaints/${id}/status`, { method: "POST", body: { status: to, reason } }))} />}
      <ChangeHistory type="complaint" id={id} />
    </section>
  );
}
