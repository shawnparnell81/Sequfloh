import { useCallback, useEffect, useState } from "react";
import { Link, useNavigate, useParams } from "react-router-dom";
import { api } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import { useTabTitle } from "../../lib/tabsContext";
import { hrs, money, type ProjectCost, type ProjectDetail } from "../../lib/projects";
import { RecordBar } from "../../components/RecordBar";
import { Hero } from "../../components/Hero";
import { Modal } from "../../components/Modal";
import { CrewSessions } from "../../components/CrewSessions";
import { fmtDate } from "../admin/AdminFrame";
import { ChangeHistory } from "../../components/ChangeHistory";
import { Loading } from "../../components/Skeleton";

type Form = { name: string; reference: string; customer: string; description: string; notes: string };
const blank: Form = { name: "", reference: "", customer: "", description: "", notes: "" };
const body = (f: Form) => ({ name: f.name, reference: f.reference.trim() || null, customer: f.customer.trim() || null, description: f.description.trim() || null, notes: f.notes.trim() || null });

function Fields({ f, setF }: { f: Form; setF: (f: Form) => void }) {
  return (
    <div className="fields two">
      <label className="span2">Project name <small>exactly as you want it shown</small><input value={f.name} onChange={(e) => setF({ ...f, name: e.target.value })} autoFocus /></label>
      <label>Reference <small>optional, your own</small><input value={f.reference} onChange={(e) => setF({ ...f, reference: e.target.value })} /></label>
      <label>Customer <small>optional</small><input value={f.customer} onChange={(e) => setF({ ...f, customer: e.target.value })} /></label>
      <label className="span2">Description <small>optional</small><textarea rows={3} value={f.description} onChange={(e) => setF({ ...f, description: e.target.value })} /></label>
      <label className="span2">Notes <small>optional</small><textarea rows={2} value={f.notes} onChange={(e) => setF({ ...f, notes: e.target.value })} /></label>
    </div>
  );
}

export function NewProject() {
  const navigate = useNavigate();
  const [f, setF] = useState<Form>(blank);
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  useTabTitle("New project");
  return (
    <>
      <Hero compact title="New Project" kicker="Orders made under it roll up here" />
      <section className="content">
        <article className="record">
          <div className="record-head"><div><div className="record-kind">Project</div><h1 className="record-title">{f.name || "Untitled"}</h1></div>
            <RecordBar editing isNew saving={busy} canEdit canDelete={false} recordName="project" onEdit={() => undefined} onDelete={() => undefined} onCancel={() => navigate("/projects")}
              onSave={async () => { setBusy(true); try { const r = await api<{ id: string }>("/api/projects", { method: "POST", body: body(f) }); navigate(`/projects/${r.id}`, { replace: true }); } catch (e) { setError((e as Error).message); } finally { setBusy(false); } }} /></div>
          {error && <div className="error">{error}</div>}
          <Fields f={f} setF={setF} />
        </article>
      </section>
    </>
  );
}

export function ProjectRecord() {
  const { id } = useParams();
  const navigate = useNavigate();
  const { can } = useAuth();
  const [p, setP] = useState<ProjectDetail | null>(null);
  const [error, setError] = useState("");
  const [editing, setEditing] = useState(false);
  const [saving, setSaving] = useState(false);
  const [f, setF] = useState<Form>(blank);
  const [costs, setCosts] = useState<ProjectCost[] | null>(null);
  const [adding, setAdding] = useState(false);
  const [cancelling, setCancelling] = useState(false);
  const [running, setRunning] = useState<{ projectId: string | null } | null>(null);
  useTabTitle(p?.name);

  const load = useCallback(() => api<ProjectDetail>(`/api/projects/${id}`).then(setP).catch((e) => setError(e.message)), [id]);
  const loadRunning = useCallback(() => { if (can("time.log")) api<{ running: { projectId: string | null } | null }>("/api/time/running").then((r) => setRunning(r.running)).catch(() => undefined); }, [can]);
  useEffect(() => { load(); loadRunning(); }, [load, loadRunning]);
  const act = async (fn: () => Promise<unknown>) => { try { await fn(); setError(""); await load(); loadRunning(); } catch (e) { setError((e as Error).message); } };

  if (!p) return <section className="content">{error ? <div className="error">{error}</div> : <Loading label="Opening project…" />}</section>;
  const open = p.status === "Open";
  const onIt = running?.projectId === p.id;
  const hasWork = p.orders.length > 0 || p.time.length > 0 || p.totals.crewHours > 0;

  return (
    <section className="content wo-record">
      <nav className="crumbs no-print"><Link to="/projects">Projects</Link><span><i>/</i><a>{p.name}</a></span></nav>
      {error && <div className="error" onClick={() => setError("")}>{error}</div>}
      <article className="record wo-head proj-head print-area">
        <div className="record-head">
          <div>
            <div className="record-kind">Project <span className={`pstat s-${p.status.toLowerCase()}`}>{p.status}</span>{p.reference && <span className="mono"> · {p.reference}</span>}</div>
            <h1 className="record-title">{p.name}</h1>
            {p.customer && <div className="record-sub">{p.customer}</div>}
          </div>
          <div className="wo-clock"><small>Total hours</small><b className={`mono${p.totals.running ? " live" : ""}`}>{hrs(p.totals.totalHours)}</b><span>{p.orders.length} orders · {p.totals.personnel} people</span></div>
          <RecordBar editing={editing} saving={saving} canEdit={can("projects.edit") && p.status !== "Cancelled"} canDelete={can("projects.delete")} recordName={`project ${p.name}`}
            deleteReason={hasWork ? "This project has work orders or time, so it can't be deleted. Close or cancel it instead; the time stays counted." : p.reports.length ? "A chargeback report uses this project, so it can't be deleted." : undefined}
            onEdit={() => { setF({ name: p.name, reference: p.reference ?? "", customer: p.customer ?? "", description: p.description ?? "", notes: p.notes ?? "" }); setEditing(true); }}
            onSave={async () => { setSaving(true); try { await api(`/api/projects/${p.id}`, { method: "PUT", body: body(f) }); setEditing(false); await load(); } catch (e) { setError((e as Error).message); } finally { setSaving(false); } }}
            onCancel={() => (editing ? setEditing(false) : navigate(-1))}
            onDelete={async () => { try { await api(`/api/projects/${p.id}`, { method: "DELETE" }); navigate("/projects"); } catch (e) { setError((e as Error).message); } }} />
        </div>
        {p.status === "Cancelled" && <div className="banner cancel">Cancelled by {p.cancelledByName} · {p.cancelledAt && fmtDate(p.cancelledAt)} · {p.cancelReason}</div>}
        {p.status === "Closed" && <div className="banner closed">Closed by <b>{p.closedByName}</b> · {p.closedAt && fmtDate(p.closedAt)}</div>}

        <div className="wo-actions no-print">
          {open && can("time.log") && !onIt && <button className="btn primary" onClick={() => act(() => api(`/api/projects/${p.id}/clock`, { method: "POST", body: { activity: null } }))}>Clock on project</button>}
          {onIt && <button className="btn stop" onClick={() => act(() => api("/api/time/clock/stop", { method: "POST" }))}>Clock off</button>}
          {open && can("wo.create") && <button className="btn" onClick={() => navigate(`/work-orders/new?projectId=${p.id}`)}>+ New work order</button>}
          {open && can("projects.edit") && <button className="btn" onClick={() => setAdding(true)}>+ Add work orders</button>}
          {can("chargebacks.edit") && <button className="btn dark" onClick={() => navigate(`/reports/chargebacks/new?projectId=${p.id}`)}>Build chargeback</button>}
          <a className="btn ghost" href={`/api/projects/${p.id}/export`}>Export Excel</a>
          {open && can("projects.edit") && <button className="btn" onClick={() => act(() => api(`/api/projects/${p.id}/close`, { method: "POST" }))}>Close project</button>}
          {!open && can("projects.edit") && <button className="btn" onClick={() => act(() => api(`/api/projects/${p.id}/reopen`, { method: "POST" }))}>Reopen</button>}
          {p.status !== "Cancelled" && can("projects.edit") && <button className="btn ghost danger-text" onClick={() => setCancelling(true)}>Cancel project</button>}
        </div>

        {editing ? <Fields f={f} setF={setF} /> : (
          <dl className="props">
            <dt>Customer</dt><dd>{p.customer ?? "—"}</dd>
            <dt>Reference</dt><dd>{p.reference ?? "—"}</dd>
            {p.description && <><dt>Description</dt><dd className="pre">{p.description}</dd></>}
            <dt>Hours</dt><dd><span className="mono">{hrs(p.totals.peopleHours)}</span> registered people · <span className="mono">{hrs(p.totals.crewHours)}</span> crew and day-worker · <span className="mono">{hrs(p.totals.projectHours)}</span> of it on the project itself</dd>
            <dt>Dates</dt><dd>{p.totals.dateFrom ? `${fmtDate(p.totals.dateFrom)} – ${fmtDate(p.totals.dateTo!)}` : "No time yet"}{p.totals.running > 0 && <b className="live-t"> · {p.totals.running} clocked on now</b>}</dd>
            <dt>Cost lines</dt><dd className="mono">{money(p.totals.costTotal)}</dd>
            <dt>Created</dt><dd>{fmtDate(p.createdAt)}{p.createdByName && ` · ${p.createdByName}`}</dd>
            {p.notes && <><dt>Notes</dt><dd className="pre">{p.notes}</dd></>}
          </dl>
        )}
      </article>

      <div className="section-label">Work orders <span className="count">{p.orders.length}</span></div>
      <table className="grid-table compact">
        <thead><tr><th>Number</th><th>Type</th><th>Description</th><th>Status</th><th>Site</th><th>Crew</th><th className="num">Hours</th><th className="no-print" /></tr></thead>
        <tbody>
          {p.orders.length === 0 && <tr className="static"><td colSpan={8} className="muted">No work orders yet. Make one with + New work order, or add existing ones.</td></tr>}
          {p.orders.map((o) => (
            <tr key={o.id} onClick={() => navigate(`/work-orders/${o.id}`)}>
              <td className="strong mono">{o.number}</td><td><span className={`typetag c-${o.typeColor}`}>{o.typeName}</span></td><td>{o.title}</td>
              <td><span className={`wstat s-${o.status.replace(/ /g, "-").toLowerCase()}`}>{o.status}</span></td>
              <td>{o.siteName ?? ""}</td>
              <td>{o.crew.map((c) => c.userName).join(", ") || "—"}</td>
              <td className="num mono">{hrs(p.orderHours[o.id])}</td>
              <td className="no-print">{can("projects.edit") && <button className="mini ghost" onClick={(e) => { e.stopPropagation(); if (confirm(`Take ${o.number} out of this project? Its time stays on the order.`)) act(() => api(`/api/projects/${p.id}/work-orders/${o.id}`, { method: "DELETE" })); }}>Remove</button>}</td>
            </tr>
          ))}
        </tbody>
      </table>

      <div className="wo-cols">
        <div>
          <div className="section-label">Hours by person <span className="count">{p.people.length}</span></div>
          <table className="grid-table compact">
            <thead><tr><th>Person</th><th className="num">Entries</th><th className="num">Hours</th></tr></thead>
            <tbody>
              {p.people.length === 0 && <tr className="static"><td colSpan={3} className="muted">No time yet.</td></tr>}
              {p.people.map((x) => <tr key={x.userId} className="static"><td>{x.userName}</td><td className="num mono">{x.entries}</td><td className="num mono">{hrs(x.hours)}</td></tr>)}
            </tbody>
          </table>
        </div>
        <div>
          <div className="section-label">Time on the project itself <span className="count">{p.time.length}</span></div>
          <table className="grid-table compact">
            <thead><tr><th>Person</th><th>Start</th><th>End</th><th className="num">Hours</th></tr></thead>
            <tbody>
              {p.time.length === 0 && <tr className="static"><td colSpan={4} className="muted">None. Order time shows on each order and in the totals.</td></tr>}
              {p.time.map((t) => <tr key={t.id} className="static"><td>{t.userName}{t.activity && <small className="muted"> · {t.activity}</small>}</td><td>{fmtDate(t.startedAt)}</td><td>{t.endedAt ? fmtDate(t.endedAt) : <b className="live-t">running</b>}</td><td className="num mono">{t.endedAt ? ((Date.parse(t.endedAt) - Date.parse(t.startedAt)) / 3600000).toFixed(2) : "—"}</td></tr>)}
            </tbody>
          </table>
        </div>
      </div>

      <CrewSessions projectId={p.id} canAdd={can("projects.edit") || can("time.manage")} onChange={load} />

      <div className="section-label">Cost lines <span className="count">{money(p.totals.costTotal)}</span>
        {costs === null && can("projects.edit") && p.status !== "Cancelled" && <button className="mini" onClick={() => setCosts(p.costs.map((c) => ({ ...c })))}>Edit cost lines</button>}</div>
      {costs === null ? (
        <table className="grid-table compact">
          <thead><tr><th>Description</th><th>Note</th><th className="num">Amount</th></tr></thead>
          <tbody>
            {p.costs.length === 0 && <tr className="static"><td colSpan={3} className="muted">No cost lines. They're typed here, never pulled from inventory, and a chargeback built from this project starts with them.</td></tr>}
            {p.costs.map((c, i) => <tr key={i} className="static"><td>{c.description}</td><td>{c.note ?? ""}</td><td className="num mono">{money(c.amount)}</td></tr>)}
          </tbody>
        </table>
      ) : (
        <>
          <CostEditor lines={costs} onChange={setCosts} withNote />
          <div className="form-actions">
            <button className="btn primary" onClick={() => act(async () => { await api(`/api/projects/${p.id}/costs`, { method: "PUT", body: costs.filter((c) => c.description.trim()) }); setCosts(null); })}>Save cost lines</button>
            <button className="btn ghost" onClick={() => setCosts(null)}>Cancel</button>
          </div>
        </>
      )}

      {can("chargebacks.view") && (
        <>
          <div className="section-label">Chargeback reports <span className="count">{p.reports.length}</span></div>
          <table className="grid-table compact">
            <thead><tr><th>Report</th><th>Title</th><th>Status</th><th className="num">Hours</th><th className="num">Total</th><th>Created</th></tr></thead>
            <tbody>
              {p.reports.length === 0 && <tr className="static"><td colSpan={6} className="muted">None yet.{can("chargebacks.edit") && " Build chargeback starts one with every order in the project."}</td></tr>}
              {p.reports.map((r) => <tr key={r.id} onClick={() => navigate(`/reports/chargebacks/${r.id}`)}><td className="strong mono">Chargeback {r.seq}</td><td>{r.title}</td><td>{r.status}</td><td className="num mono">{hrs(r.totalHours)}</td><td className="num mono">{money(r.total)}</td><td>{fmtDate(r.createdAt)}</td></tr>)}
            </tbody>
          </table>
        </>
      )}

      {adding && <AddOrders projectId={p.id} onClose={() => setAdding(false)} onDone={() => { setAdding(false); load(); }} />}
      {cancelling && <CancelDialog what="project" onClose={() => setCancelling(false)} onConfirm={(reason) => act(async () => { await api(`/api/projects/${p.id}/cancel`, { method: "POST", body: { reason } }); setCancelling(false); })} />}
      <ChangeHistory type="project" id={p.id} />
    </section>
  );
}

export function CostEditor({ lines, onChange, withNote }: { lines: ProjectCost[]; onChange: (l: ProjectCost[]) => void; withNote?: boolean }) {
  const set = (i: number, patch: Partial<ProjectCost>) => onChange(lines.map((l, j) => (j === i ? { ...l, ...patch } : l)));
  return (
    <div className="line-editor">
      {lines.map((l, i) => (
        <div key={i} className="line-row">
          <input placeholder="Description" value={l.description} onChange={(e) => set(i, { description: e.target.value })} />
          {withNote && <input placeholder="Note (optional)" value={l.note ?? ""} onChange={(e) => set(i, { note: e.target.value || null })} />}
          <input className="num-input" type="number" step="0.01" placeholder="Amount" value={Number.isNaN(l.amount) ? "" : l.amount} onChange={(e) => set(i, { amount: e.target.value === "" ? NaN : Number(e.target.value) })} />
          <button className="mini ghost" onClick={() => onChange(lines.filter((_, j) => j !== i))}>Remove</button>
        </div>
      ))}
      <button className="mini" onClick={() => onChange([...lines, { description: "", amount: NaN, note: null }])}>+ Add line</button>
    </div>
  );
}

function AddOrders({ projectId, onClose, onDone }: { projectId: string; onClose: () => void; onDone: () => void }) {
  const [q, setQ] = useState("");
  const [rows, setRows] = useState<{ id: string; number: string; title: string; status: string; partNumber: string | null }[]>([]);
  const [picked, setPicked] = useState<string[]>([]);
  const [error, setError] = useState("");
  useEffect(() => { const t = setTimeout(() => api<typeof rows>(`/api/projects/wo-lookup?q=${encodeURIComponent(q)}`).then(setRows).catch((e) => setError(e.message)), 180); return () => clearTimeout(t); }, [q]);
  return (
    <Modal wide title="Add work orders to the project" onClose={onClose} actions={<button className="rb primary" disabled={!picked.length} onClick={async () => {
      try { await api(`/api/projects/${projectId}/work-orders`, { method: "POST", body: { workOrderIds: picked } }); onDone(); } catch (e) { setError((e as Error).message); }
    }}>Add {picked.length || ""}</button>}>
      {error && <div className="error">{error}</div>}
      <input className="pm-search" type="search" placeholder="Number, description or part" value={q} onChange={(e) => setQ(e.target.value)} autoFocus />
      <p className="hint">Orders already in another project aren't listed.</p>
      <div className="pick-list">
        {rows.length === 0 && <div className="muted">No orders match.</div>}
        {rows.map((o) => (
          <label key={o.id} className="pick-row"><input type="checkbox" checked={picked.includes(o.id)} onChange={(e) => setPicked(e.target.checked ? [...picked, o.id] : picked.filter((x) => x !== o.id))} />
            <b className="mono">{o.number}</b><span>{o.title}</span><small>{o.status}{o.partNumber && ` · ${o.partNumber}`}</small></label>
        ))}
      </div>
    </Modal>
  );
}

export function CancelDialog({ what, onClose, onConfirm }: { what: string; onClose: () => void; onConfirm: (reason: string) => void }) {
  const [reason, setReason] = useState("");
  return (
    <Modal title={`Cancel this ${what}?`} onClose={onClose} actions={<button className="rb danger solid" disabled={!reason.trim()} onClick={() => onConfirm(reason.trim())}>Cancel {what}</button>}>
      <label className="fields">Reason<input value={reason} onChange={(e) => setReason(e.target.value)} autoFocus /></label>
    </Modal>
  );
}
