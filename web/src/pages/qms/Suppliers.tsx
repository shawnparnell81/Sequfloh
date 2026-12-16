import { useCallback, useEffect, useState } from "react";
import { Link, useNavigate, useParams } from "react-router-dom";
import { api } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import { useTabTitle } from "../../lib/tabsContext";
import { Modal } from "../../components/Modal";
import { PrintButton } from "../../components/RecordBar";
import { ChangeHistory } from "../../components/ChangeHistory";
import { Loading } from "../../components/Skeleton";
import { SubStrip } from "../../components/Hero";
import { AddBlankButton } from "../../components/TabPageExtras";
import { body, day, FieldsForm, isLate, Moves, Pill, Props, QmsList, type Field } from "./kit";

type SupRow = { id: string; code: string; name: string; commodity: string | null; supplierType: string; certification: string; certificateExpires: string | null; risk: string; status: string; rating: string | null; score: number | null; openScars: number; erpId: string | null };
type Card = { id: string; period: string; qualityPpm: number; onTimePercent: number; responsiveness: number; scarCount: number; score: number; rating: string; comments: string | null; createdByName: string };
type SupDetail = { supplier: SupRow & Record<string, unknown>; scorecards: Card[]; scars: { id: string; number: string; title: string; status: string; issuedOn: string; responseDue: string | null }[]; ncrs: { id: string; number: string; status: string }[]; next: string[] };
type ScarRow = { id: string; number: string; title: string; status: string; issuedOn: string; responseDue: string | null; partNumber: string | null; supplierName: string | null };
type ScarDetail = { scar: ScarRow & Record<string, unknown>; supplier: { id: string; code: string; name: string }; ncr: { id: string; number: string } | null; next: string[] };

const supFields: Field[] = [
  { key: "code", label: "Code", hint: "blank for the next SUP-xxxx", mono: true },
  { key: "name", label: "Name" },
  { key: "commodity", label: "Commodity", hint: "castings, rubber, PCBA, friction…" },
  { key: "supplierType", label: "Type", kind: "select", options: ["Material", "Component", "Outside process", "Calibration lab", "Test lab", "Other"] },
  { key: "certification", label: "Certification", kind: "select", options: ["IATF 16949", "ISO 9001", "ISO/IEC 17025", "None"] },
  { key: "certificateExpires", label: "Certificate expires", kind: "date" },
  { key: "risk", label: "Risk", kind: "select", options: ["Low", "Medium", "High"] },
  { key: "country", label: "Country" },
  { key: "contactName", label: "Contact" }, { key: "contactEmail", label: "Contact email" }, { key: "phone", label: "Phone" },
  { key: "qualityRequirements", label: "Quality requirements flowed down", kind: "long" },
  { key: "notes", label: "Notes", kind: "long" },
];
const scarFields: Field[] = [
  { key: "number", label: "Number", hint: "blank for the next SCAR-year-xxxx", mono: true },
  { key: "title", label: "Title" },
  { key: "issuedOn", label: "Issued", kind: "date" },
  { key: "responseDue", label: "Response due", kind: "date", hint: "blank: 30 days" },
  { key: "partNumber", label: "Part number", mono: true },
  { key: "quantityAffected", label: "Quantity affected", kind: "number" },
  { key: "problem", label: "Problem", kind: "long" },
];
const scarAnswers: Field[] = [
  { key: "containment", label: "Supplier containment", kind: "long" },
  { key: "rootCause", label: "Supplier root cause", kind: "long" },
  { key: "correctiveAction", label: "Supplier corrective action", kind: "long" },
  { key: "verification", label: "How we verified the fix", kind: "long" },
];

const strip = [{ path: "/m/suppliers", label: "Suppliers" }, { path: "/m/scars", label: "SCARs" }];

export function SuppliersHome() {
  const navigate = useNavigate();
  const { can } = useAuth();
  const [open, setOpen] = useState(false);
  return (
    <>
      <QmsList<SupRow> title="Supplier Quality" kicker="Approved supplier list" endpoint="/api/suppliers"
        statuses={["Prospective", "Approved", "Conditional", "Disqualified"]} extra={<SubStrip items={strip} active="/m/suppliers" />}
        canNew={can("suppliers.edit")} onNew={() => setOpen(true)} newLabel="+ Add supplier" headerExtra={<AddBlankButton tab="suppliers" section="SCAR" label="Add SCAR" />} rowPath={(r) => `/m/suppliers/${r.id}`}
        columns={[
          { label: "Code", cell: (r) => <b>{r.code}</b>, mono: true },
          { label: "Name", cell: (r) => r.name },
          { label: "Commodity", cell: (r) => r.commodity ?? "—" },
          { label: "Certification", cell: (r) => <span className={isLate(r.certificateExpires) ? "late" : undefined}>{r.certification}{r.certificateExpires ? ` · ${day(r.certificateExpires)}` : ""}</span> },
          { label: "Risk", cell: (r) => r.risk },
          { label: "Rating", cell: (r) => r.rating ? <b>{r.rating} <small className="muted">{r.score}</small></b> : "—" },
          { label: "Open SCARs", cell: (r) => r.openScars || "—", num: true },
          { label: "Status", cell: (r) => <Pill status={r.status} /> },
        ]} />
      {open && <SupplierForm onClose={() => setOpen(false)} onSaved={(id) => navigate(`/m/suppliers/${id}`)} />}
    </>
  );
}

function SupplierForm({ onClose, onSaved }: { onClose: () => void; onSaved: (id: string) => void }) {
  const [v, setV] = useState<Record<string, unknown>>({ supplierType: "Component", certification: "None", risk: "Medium" });
  const [error, setError] = useState("");
  return (
    <Modal wide title="Add supplier" onClose={onClose} actions={<button className="rb primary" onClick={async () => {
      try { const r = await api<{ id: string }>("/api/suppliers", { method: "POST", body: body(v) }); onSaved(r.id); } catch (e) { setError((e as Error).message); }
    }}>Save</button>}>
      {error && <div className="error">{error}</div>}
      <FieldsForm fields={supFields} value={v} onChange={setV} />
    </Modal>
  );
}

export function SupplierRecord() {
  const { id = "" } = useParams();
  const navigate = useNavigate();
  const { can } = useAuth();
  const [d, setD] = useState<SupDetail | null>(null);
  const [edit, setEdit] = useState<Record<string, unknown> | null>(null);
  const [card, setCard] = useState<Record<string, unknown> | null>(null);
  const [scar, setScar] = useState<Record<string, unknown> | null>(null);
  const [error, setError] = useState("");
  useTabTitle(d?.supplier.code);
  const load = useCallback(() => api<SupDetail>(`/api/suppliers/${id}`).then(setD).catch((e) => setError(e.message)), [id]);
  useEffect(() => { load(); }, [load]);
  const act = async (fn: () => Promise<unknown>) => { try { await fn(); setError(""); await load(); } catch (e) { setError((e as Error).message); } };
  if (!d) return <section className="content">{error ? <div className="error">{error}</div> : <Loading label="Opening supplier…" />}</section>;
  const s = d.supplier;
  return (
    <section className="content">
      <nav className="crumbs"><Link to="/m/suppliers">Suppliers</Link><span><i>/</i><a>{s.code}</a></span></nav>
      {error && <div className="error" onClick={() => setError("")}>{error}</div>}
      <article className="record">
        <div className="record-head">
          <div><div className="record-kind"><Pill status={s.status} /> {s.supplierType}{s.statusReason ? ` · ${String(s.statusReason)}` : ""}</div><h1 className="record-title"><span className="mono">{s.code}</span> {s.name}</h1></div>
          <div className="wo-actions no-print">
            {can("suppliers.edit") && !edit && <button className="btn" onClick={() => setEdit({ ...s })}>Edit</button>}
            {edit && <><button className="btn primary" onClick={() => act(async () => { await api(`/api/suppliers/${id}`, { method: "PUT", body: body(edit) }); setEdit(null); })}>Save</button><button className="btn" onClick={() => setEdit(null)}>Cancel</button></>}
            {can("scar.edit") && <button className="btn" onClick={() => setScar({ issuedOn: new Date().toISOString().slice(0, 10) })}>Issue SCAR</button>}
            {can("ncr.create") && <button className="btn" onClick={() => act(async () => { const r = await api<{ id: string }>(`/api/suppliers/${id}/ncr`, { method: "POST" }); navigate(`/m/ncr/${r.id}`); })}>Raise NCR</button>}
            <PrintButton />
            {can("suppliers.delete") && <button className="btn ghost danger-text" onClick={() => confirm(`Delete ${s.code}? This can't be undone.`) && act(async () => { await api(`/api/suppliers/${id}`, { method: "DELETE" }); navigate("/m/suppliers"); })}>Delete</button>}
          </div>
        </div>
        {edit ? <FieldsForm fields={supFields} value={edit} onChange={setEdit} /> : <Props fields={[...supFields.slice(2), { key: "erpId", label: "NetSuite vendor id", mono: true }]} value={s} />}
      </article>
      {can("suppliers.approve") && <Moves next={d.next} needsReason={["Conditional", "Disqualified"]} disabled={!!edit} onMove={(to, reason) => act(() => api(`/api/suppliers/${id}/status`, { method: "POST", body: { status: to, reason } }))} />}
      <div className="section-label">Scorecards {can("suppliers.edit") && <button className="mini no-print" onClick={() => setCard({ responsiveness: 8 })}>+ Add scorecard</button>}</div>
      <p className="muted">Score = quality 50% (100 − PPM ÷ 10) + on-time 30% + responsiveness 20%, less 5 per open SCAR. A 90+, B 75+, C 60+, D below. A D moves an approved supplier to Conditional.</p>
      {d.scorecards.length === 0 ? <p className="muted">No scorecards yet.</p> : (
        <table className="grid-table"><thead><tr><th>Period</th><th className="num">PPM</th><th className="num">On time %</th><th className="num">Responsiveness</th><th className="num">Open SCARs</th><th className="num">Score</th><th>Rating</th><th>By</th></tr></thead>
          <tbody>{d.scorecards.map((c) => <tr key={c.id} className="static"><td>{c.period}</td><td className="num">{c.qualityPpm}</td><td className="num">{c.onTimePercent}</td><td className="num">{c.responsiveness}</td><td className="num">{c.scarCount}</td><td className="num">{c.score}</td><td><b className={c.rating === "D" ? "t-bad" : c.rating === "A" ? "t-ok" : undefined}>{c.rating}</b></td><td>{c.createdByName}</td></tr>)}</tbody></table>
      )}
      <div className="section-label">NCRs</div>
      {d.ncrs.length === 0 ? <p className="muted">No NCRs raised from this supplier.</p> : (
        <table className="grid-table"><thead><tr><th>Number</th><th>Status</th></tr></thead>
          <tbody>{d.ncrs.map((n) => <tr key={n.id} onClick={() => navigate(`/m/ncr/${n.id}`)}><td className="mono"><b>{n.number}</b></td><td><Pill status={n.status} /></td></tr>)}</tbody></table>
      )}
      <div className="section-label">SCARs</div>
      {d.scars.length === 0 ? <p className="muted">No SCARs.</p> : (
        <table className="grid-table"><thead><tr><th>Number</th><th>Title</th><th>Issued</th><th>Due</th><th>Status</th></tr></thead>
          <tbody>{d.scars.map((x) => <tr key={x.id} onClick={() => navigate(`/m/scars/${x.id}`)}><td className="mono"><b>{x.number}</b></td><td>{x.title}</td><td>{day(x.issuedOn)}</td><td className={isLate(x.responseDue, x.status === "Closed") ? "late" : undefined}>{day(x.responseDue)}</td><td><Pill status={x.status} /></td></tr>)}</tbody></table>
      )}
      <ChangeHistory type="supplier" id={id} />
      {card && (
        <Modal title="Add scorecard" onClose={() => setCard(null)} actions={<button className="rb primary" onClick={() => act(async () => { await api(`/api/suppliers/${id}/scorecards`, { method: "POST", body: body(card) }); setCard(null); })}>Save</button>}>
          <FieldsForm value={card} onChange={setCard} fields={[
            { key: "period", label: "Period", hint: "e.g. 2026-Q4" }, { key: "qualityPpm", label: "Quality PPM", kind: "number" },
            { key: "onTimePercent", label: "On-time delivery %", kind: "number" }, { key: "responsiveness", label: "Responsiveness 1–10", kind: "number" },
            { key: "comments", label: "Comments", kind: "long" },
          ]} />
        </Modal>
      )}
      {scar && (
        <Modal wide title={`Issue SCAR to ${s.name}`} onClose={() => setScar(null)} actions={<button className="rb primary" onClick={() => act(async () => { const r = await api<{ id: string }>("/api/scars", { method: "POST", body: { ...body(scar), supplierId: id } }); navigate(`/m/scars/${r.id}`); })}>Issue</button>}>
          <FieldsForm fields={scarFields} value={scar} onChange={setScar} />
        </Modal>
      )}
    </section>
  );
}

export function ScarsHome() {
  return (
    <QmsList<ScarRow> title="Supplier Quality" kicker="Supplier corrective action requests" endpoint="/api/scars"
      statuses={["Issued", "Containment", "Root cause", "Corrective action", "Verification", "Closed", "Escalated"]} extra={<SubStrip items={strip} active="/m/scars" />}
      headerExtra={<AddBlankButton tab="suppliers" section="SCAR" label="Add SCAR" />}
      rowPath={(r) => `/m/scars/${r.id}`}
      columns={[
        { label: "Number", cell: (r) => <b>{r.number}</b>, mono: true },
        { label: "Supplier", cell: (r) => r.supplierName ?? "—" },
        { label: "Title", cell: (r) => r.title },
        { label: "Part", cell: (r) => r.partNumber ?? "—", mono: true },
        { label: "Issued", cell: (r) => day(r.issuedOn) },
        { label: "Response due", cell: (r) => <span className={isLate(r.responseDue, r.status === "Closed") ? "late" : undefined}>{day(r.responseDue)}</span> },
        { label: "Status", cell: (r) => <Pill status={r.status} /> },
      ]} />
  );
}

export function ScarRecord() {
  const { id = "" } = useParams();
  const navigate = useNavigate();
  const { can } = useAuth();
  const [d, setD] = useState<ScarDetail | null>(null);
  const [edit, setEdit] = useState<Record<string, unknown> | null>(null);
  const [error, setError] = useState("");
  useTabTitle(d?.scar.number);
  const load = useCallback(() => api<ScarDetail>(`/api/scars/${id}`).then(setD).catch((e) => setError(e.message)), [id]);
  useEffect(() => { load(); }, [load]);
  const act = async (fn: () => Promise<unknown>) => { try { await fn(); setError(""); await load(); } catch (e) { setError((e as Error).message); } };
  if (!d) return <section className="content">{error ? <div className="error">{error}</div> : <Loading label="Opening SCAR…" />}</section>;
  const x = d.scar;
  const closed = x.status === "Closed";
  return (
    <section className="content">
      <nav className="crumbs"><Link to="/m/scars">SCARs</Link><span><i>/</i><a>{x.number}</a></span></nav>
      {error && <div className="error" onClick={() => setError("")}>{error}</div>}
      <article className="record">
        <div className="record-head">
          <div><div className="record-kind"><Pill status={x.status} /> <Link to={`/m/suppliers/${d.supplier.id}`}>{d.supplier.code} {d.supplier.name}</Link></div><h1 className="record-title"><span className="mono">{x.number}</span> {x.title}</h1></div>
          <div className="wo-actions no-print">
            {can("scar.edit") && !closed && !edit && <button className="btn" onClick={() => setEdit({ ...x })}>Edit</button>}
            {edit && <><button className="btn primary" onClick={() => act(async () => { await api(`/api/scars/${id}`, { method: "PUT", body: body(edit) }); setEdit(null); })}>Save</button><button className="btn" onClick={() => setEdit(null)}>Cancel</button></>}
            {!d.ncr && can("ncr.create") && <button className="btn" onClick={() => act(async () => { const r = await api<{ id: string }>(`/api/scars/${id}/ncr`, { method: "POST" }); navigate(`/m/ncr/${r.id}`); })}>Raise NCR</button>}
            <PrintButton />
            {!closed && (can("suppliers.delete") || can("scar.close")) && <button className="btn ghost danger-text" onClick={() => confirm(`Delete ${x.number}?`) && act(async () => { await api(`/api/scars/${id}`, { method: "DELETE" }); navigate("/m/scars"); })}>Delete</button>}
          </div>
        </div>
        {edit ? <FieldsForm fields={[...scarFields, ...scarAnswers]} value={edit} onChange={setEdit} /> : <Props fields={[...scarFields.slice(2), ...scarAnswers]} value={x} />}
        {d.ncr && <dl className="props"><dt>NCR</dt><dd><Link to={`/m/ncr/${d.ncr.id}`}>{d.ncr.number}</Link></dd></dl>}
      </article>
      {(can("scar.edit") || can("scar.close")) && <Moves next={d.next} needsReason={["Escalated"]} disabled={!!edit} onMove={(to, reason) => act(() => api(`/api/scars/${id}/status`, { method: "POST", body: { status: to, reason } }))} />}
      <ChangeHistory type="scar" id={id} />
    </section>
  );
}
