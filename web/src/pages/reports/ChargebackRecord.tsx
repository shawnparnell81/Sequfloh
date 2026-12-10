import { useCallback, useEffect, useState } from "react";
import { Link, useNavigate, useParams, useSearchParams } from "react-router-dom";
import { api } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import { useTabTitle } from "../../lib/tabsContext";
import { openFull } from "../../lib/wo";
import { customRange, DEFAULT_SECTIONS, hrs, money, periodRange, previewCosts, SCOPES, SECTIONS, type CbCost, type CbPart, type CbScope, type Chargeback } from "../../lib/projects";
import { RecordBar } from "../../components/RecordBar";
import { Modal } from "../../components/Modal";
import { CancelDialog } from "../projects/ProjectRecord";
import { ChargebackDoc } from "./ChargebackDoc";
import { fmtDate } from "../admin/AdminFrame";
import { ChangeHistory } from "../../components/ChangeHistory";
import { Loading } from "../../components/Skeleton";

type LinkRow = { workOrderId: string; excluded: boolean; number: string; title: string };
type Filters = { types: { id: string; name: string }[]; lines: { id: string; name: string }[]; projects: { id: string; name: string; status: string }[] };
type F = {
  title: string; scope: CbScope; projectId: string; includeProjectTime: boolean; periodStart: string | null; periodEnd: string | null; periodLabel: string | null;
  periodKind: "keep" | "day" | "week" | "month" | "custom"; periodDate: string; from: string; to: string; filterTypeId: string; filterLineId: string; links: LinkRow[];
  supplier: string; supplierReference: string; workOrderNumber: string; partNumber: string; partDescription: string; taskDescription: string; result: string;
  quantityInspected: string; quantityBad: string; hourlyRate: string; discoveryMethod: string; supplierPartNumber: string; lotCodes: string;
  rootCause: string; correctiveAction: string; notes: string; parts: CbPart[]; costs: CbCost[]; sections: string[];
};
const today = () => { const d = new Date(); return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}-${String(d.getDate()).padStart(2, "0")}`; };
const empty = (): F => ({
  title: "", scope: "wo", projectId: "", includeProjectTime: true, periodStart: null, periodEnd: null, periodLabel: null, periodKind: "week", periodDate: today(), from: "", to: "",
  filterTypeId: "", filterLineId: "", links: [], supplier: "", supplierReference: "", workOrderNumber: "", partNumber: "", partDescription: "", taskDescription: "", result: "",
  quantityInspected: "", quantityBad: "", hourlyRate: "", discoveryMethod: "", supplierPartNumber: "", lotCodes: "", rootCause: "", correctiveAction: "", notes: "",
  parts: [], costs: [], sections: DEFAULT_SECTIONS,
});
const fromReport = (r: Chargeback): F => ({
  ...empty(), title: r.title, scope: r.scope, projectId: r.projectId ?? "", includeProjectTime: r.includeProjectTime, periodStart: r.periodStart, periodEnd: r.periodEnd, periodLabel: r.periodLabel,
  periodKind: r.scope === "period" ? "keep" : "week", filterTypeId: r.filterTypeId ?? "", filterLineId: r.filterLineId ?? "", links: r.orders.map((o) => ({ workOrderId: o.id, excluded: o.excluded, number: o.number, title: o.title })),
  supplier: r.supplier ?? "", supplierReference: r.supplierReference ?? "", workOrderNumber: r.workOrderNumber ?? "", partNumber: r.partNumber ?? "", partDescription: r.partDescription ?? "",
  taskDescription: r.taskDescription ?? "", result: r.result ?? "", quantityInspected: r.quantityInspected?.toString() ?? "", quantityBad: r.quantityBad?.toString() ?? "",
  hourlyRate: r.hourlyRate?.toString() ?? "", discoveryMethod: r.discoveryMethod ?? "", supplierPartNumber: r.supplierPartNumber ?? "", lotCodes: r.lotCodes ?? "",
  rootCause: r.rootCause ?? "", correctiveAction: r.correctiveAction ?? "", notes: r.notes ?? "", parts: r.parts.map((p) => ({ ...p })), costs: r.costs.map((c) => ({ ...c })), sections: r.sections,
});
const num = (s: string) => (s.trim() === "" ? null : Number(s));
function toBody(f: F, isNew: boolean) {
  let ps = f.periodStart, pe = f.periodEnd, pl = f.periodLabel;
  if (f.scope === "period" && f.periodKind !== "keep") {
    const r = f.periodKind === "custom" ? customRange(f.from, f.to) : periodRange(f.periodKind, new Date(f.periodDate + "T12:00:00"));
    if (r) { ps = r.start.toISOString(); pe = r.end.toISOString(); pl = r.label; }
  }
  const t = (s: string) => s.trim() || null;
  return {
    title: f.title, scope: f.scope, projectId: f.projectId || null, includeProjectTime: f.includeProjectTime, periodStart: ps, periodEnd: pe, periodLabel: pl,
    filterTypeId: f.filterTypeId || null, filterLineId: f.filterLineId || null,
    links: f.scope === "wo" || f.scope === "wos" || (!isNew && f.scope === "project") ? f.links.map((l) => ({ workOrderId: l.workOrderId, excluded: l.excluded })) : f.scope === "period" ? f.links.map((l) => ({ workOrderId: l.workOrderId, excluded: l.excluded })) : null,
    supplier: t(f.supplier), supplierReference: t(f.supplierReference), workOrderNumber: t(f.workOrderNumber), partNumber: t(f.partNumber), partDescription: t(f.partDescription),
    taskDescription: t(f.taskDescription), result: t(f.result), quantityInspected: num(f.quantityInspected), quantityBad: num(f.quantityBad), hourlyRate: num(f.hourlyRate),
    discoveryMethod: t(f.discoveryMethod), supplierPartNumber: t(f.supplierPartNumber), lotCodes: t(f.lotCodes), rootCause: t(f.rootCause), correctiveAction: t(f.correctiveAction), notes: t(f.notes),
    sections: f.sections, parts: f.parts.filter((p) => p.partNumber.trim()), costs: isNew && f.scope === "project" && f.costs.length === 0 ? null : f.costs.filter((c) => c.description.trim()),
  };
}

export function ChargebackRecord() {
  const { id } = useParams();
  const isNew = id === undefined;
  const [params] = useSearchParams();
  const navigate = useNavigate();
  const { can } = useAuth();
  const [r, setR] = useState<Chargeback | null>(null);
  const [f, setF] = useState<F>(() => { const e = empty(); const pid = params.get("projectId"); return pid ? { ...e, scope: "project", projectId: pid } : e; });
  const [editing, setEditing] = useState(isNew);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState("");
  const [sectionsOpen, setSectionsOpen] = useState(false);
  const [cancelling, setCancelling] = useState(false);
  const [filters, setFilters] = useState<Filters>({ types: [], lines: [], projects: [] });
  useTabTitle(isNew ? "New chargeback" : r ? `Chargeback ${r.seq}` : undefined);

  const load = useCallback(() => (isNew ? Promise.resolve() : api<Chargeback>(`/api/chargebacks/${id}`).then(setR).catch((e) => setError(e.message))), [id, isNew]);
  useEffect(() => { load(); }, [load]);
  useEffect(() => { if (can("chargebacks.edit") || can("chargebacks.view")) api<Filters>("/api/chargebacks/filters").then(setFilters).catch(() => undefined); }, [can]);
  useEffect(() => {
    if (isNew && f.scope === "project" && f.projectId && !f.title) {
      const p = filters.projects.find((x) => x.id === f.projectId);
      if (p) setF((x) => ({ ...x, title: `${p.name} chargeback` }));
    }
  }, [isNew, f.scope, f.projectId, f.title, filters.projects]);

  const act = async (fn: () => Promise<unknown>) => { try { await fn(); setError(""); await load(); } catch (e) { setError((e as Error).message); } };
  const save = async () => {
    setSaving(true);
    try {
      if (isNew) { const res = await api<{ id: string }>("/api/chargebacks", { method: "POST", body: toBody(f, true) }); navigate(`/reports/chargebacks/${res.id}`, { replace: true }); }
      else { await api(`/api/chargebacks/${id}`, { method: "PUT", body: toBody(f, false) }); setEditing(false); setError(""); await load(); }
    } catch (e) { setError((e as Error).message); } finally { setSaving(false); }
  };

  if (!isNew && !r) return <section className="content">{error ? <div className="error">{error}</div> : <Loading label="Opening chargeback…" />}</section>;
  const active = isNew || r!.status === "Active";
  const preview = previewCosts(r?.totalHours ?? 0, num(f.hourlyRate), f.parts, f.costs.filter((c) => !Number.isNaN(c.amount)));

  return (
    <section className="content wo-record cb-record">
      <nav className="crumbs no-print"><Link to="/reports">Reports</Link><span><i>/</i><Link to="/reports">Chargebacks</Link></span><span><i>/</i><a>{isNew ? "New" : `Chargeback ${r!.seq}`}</a></span></nav>
      {error && <div className="error" onClick={() => setError("")}>{error}</div>}
      <article className="record wo-head cb-head no-print">
        <div className="record-head">
          <div>
            <div className="record-kind">Chargeback report {r && <span className={`pstat s-${r.status.toLowerCase()}`}>{r.status}</span>}</div>
            <h1 className="record-title">{isNew ? (f.title || "New chargeback") : `Chargeback ${r!.seq}`}</h1>
            {r && <div className="record-sub">{r.title}</div>}
          </div>
          {r && <div className="wo-clock"><small>Total</small><b className="mono">{money(r.total)}</b><span>{hrs(r.totalHours)} h · {r.personnel} people</span></div>}
          <RecordBar editing={editing} isNew={isNew} saving={saving} canEdit={can("chargebacks.edit") && active} canDelete={can("chargebacks.delete")} recordName={r ? `chargeback ${r.seq}` : "chargeback"}
            onEdit={() => { setF(fromReport(r!)); setEditing(true); }} onSave={save}
            onCancel={() => (editing && !isNew ? setEditing(false) : navigate(-1))}
            onDelete={async () => { try { await api(`/api/chargebacks/${id}`, { method: "DELETE" }); navigate("/reports"); } catch (e) { setError((e as Error).message); } }} />
        </div>
        {r?.status === "Cancelled" && <div className="banner cancel">Cancelled by {r.cancelledByName} · {r.cancelledAt && fmtDate(r.cancelledAt)} · {r.cancelReason}</div>}
        {r?.stale && <div className="banner stale">Time changed, regenerate. Time on the linked work orders changed after this report was saved.{can("chargebacks.edit") && <button className="mini" onClick={() => act(() => api(`/api/chargebacks/${id}/regenerate`, { method: "POST" }))}>Regenerate</button>}</div>}
        {r && r.running > 0 && <div className="banner hold">{r.running} clock{r.running > 1 ? "s are" : " is"} still running on these orders. Running time counts once it stops.</div>}
        {r && !editing && (
          <div className="wo-actions">
            {can("chargebacks.edit") && active && <button className="btn" onClick={() => act(() => api(`/api/chargebacks/${id}/regenerate`, { method: "POST" }))}>Regenerate totals</button>}
            <button className="btn" onClick={() => setSectionsOpen(true)}>Sections ({r.sections.length})</button>
            <a className="btn ghost" href={`/api/chargebacks/${id}/export`}>Export Excel</a>
            <button className="btn ghost" onClick={() => { if (!openFull(`/view/chargeback/${id}`, `cb-${id}`)) setError("Your browser blocked the new window. Allow pop-ups for this site, then click again."); }}>Save as PDF</button>
            {can("chargebacks.edit") && active && <button className="btn ghost danger-text" onClick={() => setCancelling(true)}>Cancel report</button>}
            {can("chargebacks.edit") && !active && <button className="btn" onClick={() => act(() => api(`/api/chargebacks/${id}/reopen`, { method: "POST" }))}>Reopen</button>}
          </div>
        )}
      </article>

      {editing ? <Editor f={f} setF={setF} isNew={isNew} filters={filters} preview={preview} totalHours={r?.totalHours ?? null} /> : <div className="print-area"><ChargebackDoc r={r!} /></div>}
      {editing && <div className="form-actions no-print"><button className="btn primary" disabled={saving} onClick={save}>{saving ? "Saving…" : isNew ? "Create report" : "Save and re-total"}</button><button className="btn ghost" onClick={() => (isNew ? navigate(-1) : setEditing(false))}>Cancel</button></div>}

      {sectionsOpen && r && <SectionsDialog current={r.sections} canSave={can("chargebacks.edit") && active} onClose={() => setSectionsOpen(false)}
        onSave={(sections) => act(async () => { await api(`/api/chargebacks/${id}`, { method: "PUT", body: { ...toBody(fromReport(r), false), sections } }); setSectionsOpen(false); })} />}
      {cancelling && <CancelDialog what="report" onClose={() => setCancelling(false)} onConfirm={(reason) => act(async () => { await api(`/api/chargebacks/${id}/cancel`, { method: "POST", body: { reason } }); setCancelling(false); })} />}
      <ChangeHistory type="chargeback" id={id} />
    </section>
  );
}

function SectionsDialog({ current, canSave, onClose, onSave }: { current: string[]; canSave: boolean; onClose: () => void; onSave: (s: string[]) => void }) {
  const [on, setOn] = useState<string[]>(current);
  const box = (k: string, label: string) => (
    <label key={k} className="inline-check"><input type="checkbox" checked={on.includes(k)} disabled={!canSave} onChange={(e) => setOn(e.target.checked ? SECTIONS.map((s) => s.key).filter((x) => x === k || on.includes(x)) : on.filter((x) => x !== k))} />{label}</label>
  );
  return (
    <Modal wide title="Sections for the screen, PDF and Excel" onClose={onClose} actions={canSave && <button className="rb primary" onClick={() => onSave(on)}>Save sections</button>}>
      <div className="sec-grid">
        <div><h4>Report</h4>{SECTIONS.filter((s) => s.group === "report").map((s) => box(s.key, s.label))}</div>
        <div><h4>Summaries</h4>{SECTIONS.filter((s) => s.group === "summaries").map((s) => box(s.key, s.label))}
          <button className="mini ghost" onClick={() => setOn(DEFAULT_SECTIONS)} disabled={!canSave}>Back to the defaults</button>
          <p className="hint">Attachments, photos, pause and hold time, and charts come in a later release.</p></div>
      </div>
    </Modal>
  );
}

type Pick = { id: string; number: string; title: string; status: string; partNumber: string | null; partDescription: string | null; customer: string | null; projectName: string | null };

function Editor({ f, setF, isNew, filters, preview, totalHours }: { f: F; setF: (f: F) => void; isNew: boolean; filters: Filters; preview: ReturnType<typeof previewCosts>; totalHours: number | null }) {
  const [q, setQ] = useState("");
  const [found, setFound] = useState<Pick[]>([]);
  useEffect(() => {
    if (f.scope !== "wo" && f.scope !== "wos") return;
    const t = setTimeout(() => api<Pick[]>(`/api/chargebacks/wo-lookup?q=${encodeURIComponent(q)}`).then(setFound).catch(() => setFound([])), 180);
    return () => clearTimeout(t);
  }, [q, f.scope]);
  const s = (k: keyof F) => (e: { target: { value: string } }) => setF({ ...f, [k]: e.target.value });
  const link = (o: Pick) => {
    if (f.links.some((l) => l.workOrderId === o.id)) return;
    const row = { workOrderId: o.id, excluded: false, number: o.number, title: o.title };
    if (f.scope === "wo") {
      // Copies what the order already says into empty fields; nothing is made up and everything stays editable.
      setF({ ...f, links: [row], workOrderNumber: f.workOrderNumber || o.number, partNumber: f.partNumber || o.partNumber || "", partDescription: f.partDescription || o.partDescription || "",
        taskDescription: f.taskDescription || o.title, title: f.title || `${o.number} chargeback` });
    } else setF({ ...f, links: [...f.links, row] });
  };
  const setPart = (i: number, patch: Partial<CbPart>) => setF({ ...f, parts: f.parts.map((p, j) => (j === i ? { ...p, ...patch } : p)) });
  const setCost = (i: number, patch: Partial<CbCost>) => setF({ ...f, costs: f.costs.map((c, j) => (j === i ? { ...c, ...patch } : c)) });

  return (
    <div className="cb-editor no-print">
      <div className="section-label">What the report covers</div>
      <div className="scope-pick">{SCOPES.map((x) => (
        <button key={x.key} className={f.scope === x.key ? "on" : ""} onClick={() => setF({ ...f, scope: x.key, links: x.key === f.scope ? f.links : [] })}><b>{x.label}</b><small>{x.hint}</small></button>
      ))}</div>

      {(f.scope === "wo" || f.scope === "wos") && (
        <div className="cb-links">
          <table className="grid-table compact">
            <thead><tr><th>Linked order</th><th>Description</th>{f.scope === "wos" && <th>Included</th>}<th /></tr></thead>
            <tbody>
              {f.links.length === 0 && <tr className="static"><td colSpan={4} className="muted">{f.scope === "wo" ? "Link the order below, or type its number in Work order number if it isn't in the app." : "Link orders below."}</td></tr>}
              {f.links.map((l, i) => (
                <tr key={l.workOrderId} className={`static${l.excluded ? " left-out" : ""}`}><td className="mono strong">{l.number}</td><td>{l.title}</td>
                  {f.scope === "wos" && <td><label className="inline-check"><input type="checkbox" checked={!l.excluded} onChange={(e) => setF({ ...f, links: f.links.map((x, j) => (j === i ? { ...x, excluded: !e.target.checked } : x)) })} />{l.excluded ? "Left out" : "Yes"}</label></td>}
                  <td><button className="mini ghost" onClick={() => setF({ ...f, links: f.links.filter((_, j) => j !== i) })}>Unlink</button></td></tr>
              ))}
            </tbody>
          </table>
          {(f.scope === "wos" || f.links.length === 0) && (
            <div className="wo-find">
              <input className="pm-search" type="search" placeholder="Find a work order: number, description or part" value={q} onChange={(e) => setQ(e.target.value)} />
              <div className="pick-list">{found.filter((o) => !f.links.some((l) => l.workOrderId === o.id)).slice(0, 8).map((o) => (
                <button key={o.id} className="pick-row" onClick={() => link(o)}><b className="mono">{o.number}</b><span>{o.title}</span><small>{o.status}{o.partNumber && ` · ${o.partNumber}`}{o.projectName && ` · ${o.projectName}`}</small></button>
              ))}</div>
            </div>
          )}
        </div>
      )}

      {f.scope === "project" && (
        <div className="fields two">
          <label>Project<select value={f.projectId} onChange={s("projectId")}><option value="">Pick a project…</option>{filters.projects.map((p) => <option key={p.id} value={p.id}>{p.name}{p.status !== "Open" ? ` (${p.status.toLowerCase()})` : ""}</option>)}</select></label>
          <label className="switch-row"><input type="checkbox" checked={f.includeProjectTime} onChange={(e) => setF({ ...f, includeProjectTime: e.target.checked })} /><span className="switch" aria-hidden /><span><b>Include time on the project itself</b><small>Time and crew sessions logged on the project, not on one of its orders.</small></span></label>
          {!isNew && f.links.length > 0 && (
            <div className="span2">
              <table className="grid-table compact"><thead><tr><th>Order in the project</th><th>Description</th><th>Included</th></tr></thead>
                <tbody>{f.links.map((l, i) => (
                  <tr key={l.workOrderId} className={`static${l.excluded ? " left-out" : ""}`}><td className="mono strong">{l.number}</td><td>{l.title}</td>
                    <td><label className="inline-check"><input type="checkbox" checked={!l.excluded} onChange={(e) => setF({ ...f, links: f.links.map((x, j) => (j === i ? { ...x, excluded: !e.target.checked } : x)) })} />{l.excluded ? "Left out" : "Yes"}</label></td></tr>))}</tbody></table>
            </div>
          )}
          {isNew && <p className="hint span2">Every order in the project comes in. After it's made you can leave any of them out. The project's cost lines are copied in as other cost lines.</p>}
        </div>
      )}

      {f.scope === "period" && (
        <div className="fields two">
          <div className="span2 chips-filter period-kind">{f.periodLabel && <button className={f.periodKind === "keep" ? "on" : ""} onClick={() => setF({ ...f, periodKind: "keep" })}>Saved: {f.periodLabel}</button>}{(["day", "week", "month", "custom"] as const).map((k) => <button key={k} className={f.periodKind === k ? "on" : ""} onClick={() => setF({ ...f, periodKind: k })}>{k === "custom" ? "Custom range" : k[0].toUpperCase() + k.slice(1)}</button>)}</div>
          {f.periodKind === "keep" ? <p className="hint">Keeps the saved period. Pick Day, Week, Month or Custom range to change it.</p> : f.periodKind !== "custom" ? <label>{f.periodKind === "day" ? "Day" : `Any day in the ${f.periodKind}`}<input type="date" value={f.periodDate} onChange={s("periodDate")} /></label>
            : <><label>From<input type="date" value={f.from} onChange={s("from")} /></label><label>To<input type="date" value={f.to} onChange={s("to")} /></label></>}
          <label>Work order type <small>optional</small><select value={f.filterTypeId} onChange={s("filterTypeId")}><option value="">Every type</option>{filters.types.map((t) => <option key={t.id} value={t.id}>{t.name}</option>)}</select></label>
          <label>Product line <small>optional</small><select value={f.filterLineId} onChange={s("filterLineId")}><option value="">Every line</option>{filters.lines.map((t) => <option key={t.id} value={t.id}>{t.name}</option>)}</select></label>
          <label>Project <small>optional</small><select value={f.projectId} onChange={s("projectId")}><option value="">Any project or none</option>{filters.projects.map((t) => <option key={t.id} value={t.id}>{t.name}</option>)}</select></label>
          <p className="hint span2">{f.periodKind !== "keep" && (() => { const r = f.periodKind === "custom" ? customRange(f.from, f.to) : periodRange(f.periodKind, new Date(f.periodDate + "T12:00:00")); return r ? `Covers ${r.label}. Only time inside the period counts.` : "Pick the dates."; })()} Sub-type and site filters aren't in TORQ'D, so they aren't offered.</p>
        </div>
      )}

      <div className="section-label">Report details</div>
      <div className="fields two">
        <label className="span2">Report title<input value={f.title} onChange={s("title")} /></label>
        <label>Supplier<input value={f.supplier} onChange={s("supplier")} /></label>
        <label>Supplier reference<input value={f.supplierReference} onChange={s("supplierReference")} /></label>
        <label>Work order number <small>as typed</small><input value={f.workOrderNumber} onChange={s("workOrderNumber")} /></label>
        <label>Part number<input value={f.partNumber} onChange={s("partNumber")} /></label>
        <label className="span2">Part description<input value={f.partDescription} onChange={s("partDescription")} /></label>
        <label className="span2">Task description<textarea rows={2} value={f.taskDescription} onChange={s("taskDescription")} /></label>
        <label>Result<input value={f.result} onChange={s("result")} /></label>
        <label>Discovery method<input value={f.discoveryMethod} onChange={s("discoveryMethod")} /></label>
        <label>Quantity inspected<input type="number" min="0" value={f.quantityInspected} onChange={s("quantityInspected")} /></label>
        <label>Quantity bad<input type="number" min="0" value={f.quantityBad} onChange={s("quantityBad")} /></label>
        <label>Supplier part number<input value={f.supplierPartNumber} onChange={s("supplierPartNumber")} /></label>
        <label>Lot or date codes<input value={f.lotCodes} onChange={s("lotCodes")} /></label>
        <label className="span2">Supplier root cause<textarea rows={2} value={f.rootCause} onChange={s("rootCause")} /></label>
        <label className="span2">Corrective action requested<textarea rows={2} value={f.correctiveAction} onChange={s("correctiveAction")} /></label>
        <label className="span2">Notes<textarea rows={2} value={f.notes} onChange={s("notes")} /></label>
      </div>

      <div className="section-label">Parts replaced <small>typed here, never pulled from stock</small></div>
      <div className="line-editor">
        {f.parts.map((p, i) => (
          <div key={i} className="line-row">
            <input placeholder="Part number" value={p.partNumber} onChange={(e) => setPart(i, { partNumber: e.target.value })} />
            <input placeholder="Description (optional)" value={p.description ?? ""} onChange={(e) => setPart(i, { description: e.target.value || null })} />
            <input className="num-input" type="number" min="0" step="any" placeholder="Qty" value={p.quantity} onChange={(e) => setPart(i, { quantity: Number(e.target.value) })} />
            <input className="num-input" type="number" min="0" step="0.01" placeholder="Unit cost" value={p.unitCost ?? ""} onChange={(e) => setPart(i, { unitCost: e.target.value === "" ? null : Number(e.target.value) })} />
            <button className="mini ghost" onClick={() => setF({ ...f, parts: f.parts.filter((_, j) => j !== i) })}>Remove</button>
          </div>
        ))}
        <button className="mini" onClick={() => setF({ ...f, parts: [...f.parts, { partNumber: "", description: null, quantity: 1, unitCost: null }] })}>+ Add part</button>
      </div>

      <div className="section-label">Other cost lines</div>
      <div className="line-editor">
        {f.costs.map((c, i) => (
          <div key={i} className="line-row">
            <input placeholder="Description" value={c.description} onChange={(e) => setCost(i, { description: e.target.value })} />
            <input className="num-input" type="number" step="0.01" placeholder="Amount" value={Number.isNaN(c.amount) ? "" : c.amount} onChange={(e) => setCost(i, { amount: e.target.value === "" ? NaN : Number(e.target.value) })} />
            <button className="mini ghost" onClick={() => setF({ ...f, costs: f.costs.filter((_, j) => j !== i) })}>Remove</button>
          </div>
        ))}
        <button className="mini" onClick={() => setF({ ...f, costs: [...f.costs, { description: "", amount: NaN }] })}>+ Add cost line</button>
      </div>

      <div className="section-label">Money</div>
      <div className="fields two">
        <label>Hourly rate <small>entered per report · blank leaves labor blank</small><input type="number" min="0" step="0.01" value={f.hourlyRate} onChange={s("hourlyRate")} /></label>
        <div className="cb-preview">
          {totalHours === null ? <span>Hours, personnel and dates are worked out from the linked orders when you create the report.</span> : <>
            <span>Hours <b className="mono">{hrs(totalHours)}</b></span><span>Labor <b className="mono">{money(preview.labor)}</b></span><span>Parts <b className="mono">{money(preview.partsCost)}</b></span>
            <span>Other <b className="mono">{money(preview.other)}</b></span><span>Total <b className="mono">{money(preview.total)}</b></span></>}
        </div>
      </div>
    </div>
  );
}
