import { useCallback, useEffect, useState } from "react";
import { Link, useNavigate, useParams } from "react-router-dom";
import { api } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import { useTabTitle } from "../../lib/tabsContext";
import { Modal } from "../../components/Modal";
import { SubStrip } from "../../components/Hero";
import { PrintButton } from "../../components/RecordBar";
import { ChangeHistory } from "../../components/ChangeHistory";
import { Loading } from "../../components/Skeleton";
import { PartPicker } from "../wo/Pickers";
import type { PartPick } from "../../lib/wo";
import { body, day, FieldsForm, isLate, Moves, Pill, Props, QmsList, type Field } from "./kit";

export type CapaRow = { id: string; number: string; title: string; kind: string; source: string; severity: string | null; partNumber: string | null; ownerName: string | null; dueDate: string | null; status: string };
type Capa = CapaRow & Record<string, unknown>;
type Action = { id: string; kind: string; description: string; ownerName: string | null; dueDate: string | null; status: string; verifiedByName: string | null };
type Detail = { capa: Capa; actions: Action[]; ncr: { id: string; number: string } | null; complaint: { id: string; number: string } | null; supplier: { id: string; code: string; name: string } | null; customer: { id: string; name: string } | null; next: string[] };
type Parties = { customers: { id: string; name: string; isHidden: boolean }[]; suppliers: { id: string; code: string; name: string }[] };

const ncrStrip = [
  { path: "/m/ncr", label: "NCRs" },
  { path: "/m/ncr/8d", label: "8D" },
];

function useParties() {
  const [p, setP] = useState<Parties | null>(null);
  useEffect(() => { api<Parties>("/api/capa/parties").then(setP).catch(() => setP({ customers: [], suppliers: [] })); }, []);
  return p;
}

function PartyFields({ customerId, supplierId, onCustomer, onSupplier }: { customerId: string; supplierId: string; onCustomer: (id: string) => void; onSupplier: (id: string) => void }) {
  const parties = useParties();
  const customers = (parties?.customers ?? []).filter((c) => !c.isHidden || c.id === customerId);
  return (
    <div className="fields two no-print">
      <label>Customer <small>optional</small>
        <select value={customerId} onChange={(e) => onCustomer(e.target.value)}>
          <option value="">—</option>
          {customers.map((c) => <option key={c.id} value={c.id}>{c.name}</option>)}
        </select>
      </label>
      <label>Supplier <small>optional</small>
        <select value={supplierId} onChange={(e) => onSupplier(e.target.value)}>
          <option value="">—</option>
          {(parties?.suppliers ?? []).map((s) => <option key={s.id} value={s.id}>{s.code} {s.name}</option>)}
        </select>
      </label>
    </div>
  );
}

const KINDS = ["Corrective", "Preventive"];
const SOURCES = ["NCR", "Complaint", "Audit", "SCAR", "Management review", "SPC", "Risk", "Other"];
const SEVERITIES = ["Minor", "Major", "Critical"];
const METHODS = ["5 Why", "Ishikawa", "Is / Is not", "Fault tree", "Other"];

const head: Field[] = [
  { key: "number", label: "Number", hint: "blank for the next CAPA-year-xxxx", mono: true },
  { key: "title", label: "Title" },
  { key: "kind", label: "Kind", kind: "select", options: KINDS },
  { key: "source", label: "Source", kind: "select", options: SOURCES },
  { key: "severity", label: "Severity", kind: "select", options: SEVERITIES },
  { key: "ownerName", label: "Owner" },
  { key: "dueDate", label: "Due", kind: "date" },
];
/** The 8 disciplines, in order. D5 is the action list. */
const steps: { d: string; title: string; fields: Field[] }[] = [
  { d: "D1", title: "Team", fields: [{ key: "team", label: "Team members", kind: "long" }] },
  { d: "D2", title: "Describe the problem", fields: [{ key: "problem", label: "Problem (who, what, where, when, how many)", kind: "long" }] },
  { d: "D3", title: "Containment", fields: [{ key: "containment", label: "Containment", kind: "long" }] },
  { d: "D4", title: "Root cause", fields: [{ key: "rootCauseMethod", label: "Method", kind: "select", options: METHODS }, { key: "rootCause", label: "Root cause", kind: "long" }, { key: "escapePoint", label: "Escape point (why it wasn't caught)", kind: "long" }] },
  { d: "D6", title: "Verify effectiveness", fields: [{ key: "verification", label: "How the actions were proven effective", kind: "long" }] },
  { d: "D7", title: "Prevent recurrence", fields: [{ key: "prevention", label: "Systemic changes: PFMEA, control plan, work instructions, lessons learned", kind: "long" }] },
  { d: "D8", title: "Close and recognize the team", fields: [{ key: "closure", label: "Closure note", kind: "long" }] },
];

export function CapaHome() {
  const navigate = useNavigate();
  const { can } = useAuth();
  const [open, setOpen] = useState(false);
  return (
    <>
      <QmsList<CapaRow> title="CAPA / 8D" kicker="Corrective and preventive action" endpoint="/api/capa"
        statuses={["Open", "In progress", "Verifying", "Closed", "Cancelled", "overdue"]}
        canNew={can("capa.edit")} onNew={() => setOpen(true)} newLabel="+ New CAPA" rowPath={(r) => `/m/capa/${r.id}`}
        columns={[
          { label: "Number", cell: (r) => <b>{r.number}</b>, mono: true },
          { label: "Title", cell: (r) => r.title },
          { label: "Source", cell: (r) => r.source },
          { label: "Part", cell: (r) => r.partNumber ?? "—", mono: true },
          { label: "Owner", cell: (r) => r.ownerName ?? "—" },
          { label: "Due", cell: (r) => <span className={isLate(r.dueDate, r.status === "Closed" || r.status === "Cancelled") ? "late" : undefined}>{day(r.dueDate)}</span> },
          { label: "Status", cell: (r) => <Pill status={r.status} /> },
        ]} />
      {open && <NewCapa onClose={() => setOpen(false)} onSaved={(id) => navigate(`/m/capa/${id}`)} />}
    </>
  );
}

export function EightDHome() {
  const navigate = useNavigate();
  const { can } = useAuth();
  const [open, setOpen] = useState(false);
  return (
    <>
      <QmsList<CapaRow> title="NCR" kicker="8D" endpoint="/api/capa"
        statuses={["Open", "In progress", "Verifying", "Closed", "Cancelled", "overdue"]}
        extra={<SubStrip active="/m/ncr/8d" items={ncrStrip.map((i) => ({ ...i, on: i.path === "/m/ncr/8d" }))} />}
        canNew={can("capa.edit")} onNew={() => setOpen(true)} newLabel="+ New 8D" rowPath={(r) => `/m/capa/${r.id}`}
        columns={[
          { label: "Number", cell: (r) => <b>{r.number}</b>, mono: true },
          { label: "Title", cell: (r) => r.title },
          { label: "Source", cell: (r) => r.source },
          { label: "Part", cell: (r) => r.partNumber ?? "—", mono: true },
          { label: "Owner", cell: (r) => r.ownerName ?? "—" },
          { label: "Due", cell: (r) => <span className={isLate(r.dueDate, r.status === "Closed" || r.status === "Cancelled") ? "late" : undefined}>{day(r.dueDate)}</span> },
          { label: "Status", cell: (r) => <Pill status={r.status} /> },
        ]} />
      {open && <NewCapa source="Other" title="New 8D" onClose={() => setOpen(false)} onSaved={(id) => navigate(`/m/capa/${id}`)} />}
    </>
  );
}

export function NewCapa({ onClose, onSaved, source = "NCR", title = "New CAPA" }: { onClose: () => void; onSaved: (id: string) => void; source?: string; title?: string }) {
  const [v, setV] = useState<Record<string, unknown>>({ kind: "Corrective", source });
  const [part, setPart] = useState<PartPick | null>(null);
  const [customerId, setCustomerId] = useState("");
  const [supplierId, setSupplierId] = useState("");
  const [error, setError] = useState("");
  const save = async () => {
    try {
      const r = await api<{ id: string }>("/api/capa", { method: "POST", body: { ...body(v), partId: part?.id ?? null, partNumber: part?.partNumber ?? null, customerId: customerId || null, supplierId: supplierId || null } });
      onSaved(r.id);
    } catch (e) { setError((e as Error).message); }
  };
  return (
    <Modal wide title={title} onClose={onClose} actions={<button className="rb primary" onClick={save}>Create</button>}>
      {error && <div className="error">{error}</div>}
      <FieldsForm fields={head} value={v} onChange={setV} />
      <PartyFields customerId={customerId} supplierId={supplierId} onCustomer={setCustomerId} onSupplier={setSupplierId} />
      <div className="fields"><label>Part <small>optional</small><PartPicker value={part} onPick={setPart} /></label></div>
      <FieldsForm fields={[{ key: "problem", label: "Problem (D2)", kind: "long" }]} value={v} onChange={setV} />
    </Modal>
  );
}

export function CapaRecord() {
  const { id = "" } = useParams();
  const navigate = useNavigate();
  const { can } = useAuth();
  const [d, setD] = useState<Detail | null>(null);
  const [edit, setEdit] = useState<Record<string, unknown> | null>(null);
  const [error, setError] = useState("");
  const [adding, setAdding] = useState(false);
  useTabTitle(d?.capa.number);
  const load = useCallback(() => api<Detail>(`/api/capa/${id}`).then(setD).catch((e) => setError(e.message)), [id]);
  useEffect(() => { load(); }, [load]);
  const act = async (fn: () => Promise<unknown>) => { try { await fn(); setError(""); await load(); } catch (e) { setError((e as Error).message); } };
  if (!d) return <section className="content">{error ? <div className="error">{error}</div> : <Loading label="Opening CAPA…" />}</section>;
  const c = d.capa;
  const locked = c.status === "Closed" || c.status === "Cancelled";
  const editable = can("capa.edit") && !locked;
  const save = () => act(async () => { await api(`/api/capa/${id}`, { method: "PUT", body: body(edit!) }); setEdit(null); });
  return (
    <section className="content">
      <nav className="crumbs"><Link to="/m/capa">CAPA</Link><span><i>/</i><a>{c.number}</a></span></nav>
      {error && <div className="error" onClick={() => setError("")}>{error}</div>}
      <article className="record">
        <div className="record-head">
          <div><div className="record-kind"><Pill status={c.status} /> {c.kind} · {c.source}</div><h1 className="record-title"><span className="mono">{c.number}</span> {c.title}</h1></div>
          <div className="wo-actions no-print">
            {editable && !edit && <button className="btn" onClick={() => setEdit({ ...c })}>Edit</button>}
            {edit && <><button className="btn primary" onClick={save}>Save</button><button className="btn" onClick={() => setEdit(null)}>Cancel</button></>}
            <PrintButton />
            {can("capa.delete") && <button className="btn ghost danger-text" onClick={() => confirm(`Delete ${c.number} and its actions? This can't be undone.`) && act(async () => { await api(`/api/capa/${id}`, { method: "DELETE" }); navigate("/m/capa"); })}>Delete</button>}
          </div>
        </div>
        {edit ? <>
          <FieldsForm fields={head} value={edit} onChange={setEdit} />
          <PartyFields customerId={String(edit.customerId ?? "")} supplierId={String(edit.supplierId ?? "")} onCustomer={(id) => setEdit({ ...edit, customerId: id || null })} onSupplier={(id) => setEdit({ ...edit, supplierId: id || null })} />
        </> : <Props fields={[...head.slice(2), { key: "partNumber", label: "Part", mono: true }]} value={c} />}
        <dl className="props">
          <dt>Customer</dt><dd>{d.customer?.name ?? "—"}</dd>
          <dt>Supplier</dt><dd>{d.supplier ? <Link to={`/m/suppliers/${d.supplier.id}`}>{d.supplier.code} {d.supplier.name}</Link> : "—"}</dd>
          {d.ncr && <><dt>NCR</dt><dd><Link to={`/m/ncr/${d.ncr.id}`}>{d.ncr.number}</Link></dd></>}
          {d.complaint && <><dt>Complaint</dt><dd><Link to={`/m/complaints/${d.complaint.id}`}>{d.complaint.number}</Link></dd></>}
          {c.closedByName ? <><dt>Closed</dt><dd>{String(c.closedByName)} · {day(String(c.closedAt ?? "").slice(0, 10))}</dd></> : null}
        </dl>
      </article>
      {(can("capa.edit") || can("capa.close")) && <Moves next={d.next} needsReason={["Cancelled"]} disabled={!!edit} onMove={(to, reason) => act(() => api(`/api/capa/${id}/status`, { method: "POST", body: { status: to, reason } }))} />}

      <div className="qms-steps">
        {steps.slice(0, 4).map((s) => <Step key={s.d} s={s} c={c} edit={edit} setEdit={setEdit} />)}
        <div className="qms-step">
          <h3><b>D5</b> Actions {editable && <button className="mini no-print" onClick={() => setAdding(true)}>+ Add action</button>}</h3>
          {d.actions.length === 0 ? <p className="muted">No actions yet.</p> : (
            <table className="grid-table"><thead><tr><th>Kind</th><th>Action</th><th>Owner</th><th>Due</th><th>Status</th><th className="no-print"></th></tr></thead>
              <tbody>{d.actions.map((a) => (
                <tr key={a.id} className="static">
                  <td>{a.kind}</td><td className="pre">{a.description}</td><td>{a.ownerName ?? "—"}</td>
                  <td className={isLate(a.dueDate, a.status !== "Open") ? "late" : undefined}>{day(a.dueDate)}</td>
                  <td><Pill status={a.status} />{a.verifiedByName && <small className="muted"> {a.verifiedByName}</small>}</td>
                  <td className="no-print">
                    {!locked && a.status === "Open" && can("capa.edit") && <button className="mini" onClick={() => act(() => api(`/api/capa/${id}/actions/${a.id}/status`, { method: "POST", body: { status: "Done" } }))}>Done</button>}
                    {!locked && a.status === "Done" && can("capa.close") && <button className="mini" onClick={() => act(() => api(`/api/capa/${id}/actions/${a.id}/status`, { method: "POST", body: { status: "Verified" } }))}>Verify</button>}
                    {!locked && a.status !== "Open" && can("capa.edit") && <button className="mini ghost" onClick={() => act(() => api(`/api/capa/${id}/actions/${a.id}/status`, { method: "POST", body: { status: "Open" } }))}>Reopen</button>}
                    {!locked && a.status !== "Verified" && can("capa.delete") && <button className="mini ghost danger-text" onClick={() => confirm("Delete this action?") && act(() => api(`/api/capa/${id}/actions/${a.id}`, { method: "DELETE" }))}>Delete</button>}
                  </td>
                </tr>
              ))}</tbody></table>
          )}
        </div>
        {steps.slice(4).map((s) => <Step key={s.d} s={s} c={c} edit={edit} setEdit={setEdit} />)}
      </div>
      {editable && !edit && <p className="no-print"><button className="btn" onClick={() => setEdit({ ...c })}>Edit the 8D steps</button></p>}
      <ChangeHistory type="capa" id={id} />
      {adding && <AddAction onClose={() => setAdding(false)} onSave={(v) => act(async () => { await api(`/api/capa/${id}/actions`, { method: "POST", body: body(v) }); setAdding(false); })} />}
    </section>
  );
}

function Step({ s, c, edit, setEdit }: { s: { d: string; title: string; fields: Field[] }; c: Capa; edit: Record<string, unknown> | null; setEdit: (v: Record<string, unknown>) => void }) {
  return (
    <div className="qms-step">
      <h3><b>{s.d}</b> {s.title}</h3>
      {edit ? <FieldsForm fields={s.fields} value={edit} onChange={setEdit} /> : <Props fields={s.fields} value={c} />}
    </div>
  );
}

function AddAction({ onClose, onSave }: { onClose: () => void; onSave: (v: Record<string, unknown>) => void }) {
  const [v, setV] = useState<Record<string, unknown>>({ kind: "Corrective" });
  return (
    <Modal title="Add action" onClose={onClose} actions={<button className="rb primary" onClick={() => onSave(v)}>Add</button>}>
      <FieldsForm value={v} onChange={setV} fields={[
        { key: "kind", label: "Kind", kind: "select", options: ["Containment", "Corrective", "Preventive"] },
        { key: "ownerName", label: "Owner" }, { key: "dueDate", label: "Due", kind: "date" },
        { key: "description", label: "Action", kind: "long" },
      ]} />
    </Modal>
  );
}
