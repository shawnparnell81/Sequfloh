import { useCallback, useEffect, useState } from "react";
import { Link, useNavigate, useParams, useSearchParams } from "react-router-dom";
import { api, upload } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import { useTabTitle } from "../../lib/tabsContext";
import { WoChat } from "./WoChat";
import { fmtSize, typeBadge } from "../../lib/files";
import { clock, HAS_TIME, hours, openFull, totalSeconds, type PartPick, type WoDetail, type WoDrawing, type WoPartLine } from "../../lib/wo";
import { Face } from "../../components/Face";
import { RecordBar } from "../../components/RecordBar";
import { Modal } from "../../components/Modal";
import { fmtDate } from "../admin/AdminFrame";
import { fmtYmd } from "../../lib/dates";
import { TesterFilesPanel } from "./TesterFilesPanel";
import { useWoActions } from "./actions";
import { FormSelect, PartPicker, PickWoDrawing, VendorChoice, WiSelect } from "./Pickers";
import { SourceBadge } from "../../components/SourceBadge";
import { drawingSource, hasJinboAndSensen } from "../../lib/wo";
import { PartsListEditor, PartsListView, cleanLines } from "./PartsList";
import { CrewSessions } from "../../components/CrewSessions";
import { AssignSiteFields, PauseButtons, clockChanged, usePriorities } from "../../lib/floor";
import { ChangeHistory } from "../../components/ChangeHistory";
import { DueTag } from "../../components/DueTag";
import { Loading } from "../../components/Skeleton";
import { FaiSteps } from "./FaiSteps";
import { Menu } from "../../components/Menu";
import { Copy } from "../../components/Copy";

const BLOCKED = "Your browser blocked the new window. Allow pop-ups for this site, then click again.";

export function WoRecord() {
  const { id } = useParams();
  const [params, setParams] = useSearchParams();
  const navigate = useNavigate();
  const { can, state } = useAuth();
  const me = state.status === "signedIn" ? state.me : null;
  const [w, setW] = useState<WoDetail | null>(null);
  const [error, setError] = useState("");
  const [editing, setEditing] = useState(false);
  const [saving, setSaving] = useState(false);
  const [f, setF] = useState({ title: "", customer: "", quantity: "", notes: "", workCompleted: "", signOff: false, wi: "", form: "", priority: "Normal", dueDate: "", siteId: "", findings: "", include8D: false, dateDiscovered: "", discoveredBy: "", purchaseOrder: "", qtyAffected: "", warrantyClaim: "", recallNumber: "", repairMethod: "" });
  const priorities = usePriorities();
  const [part, setPart] = useState<PartPick | null>(null);
  const [partCleared, setPartCleared] = useState(false);
  const [lines, setLines] = useState<WoPartLine[] | null>(null);
  const [people, setPeople] = useState<{ id: string; displayName: string }[]>([]);
  const [drop, setDrop] = useState(false);
  const [now, setNow] = useState(Date.now());
  const [renumber, setRenumber] = useState<string | null>(null);
  const [pickingDwg, setPickingDwg] = useState(false);
  useTabTitle(w?.number);

  const load = useCallback(() => api<WoDetail>(`/api/wo/${id}`).then(setW).catch((e) => setError(e.message)), [id]);
  useEffect(() => { load(); const t = setInterval(() => setNow(Date.now()), 1000); const p = setInterval(load, 15000); return () => { clearInterval(t); clearInterval(p); }; }, [load]);
  useEffect(() => { if (can("wo.edit")) api<{ id: string; displayName: string }[]>("/api/wo/people").then(setPeople).catch(() => undefined); }, [can]);
  const { ask, post, dialog } = useWoActions(() => { load(); clockChanged(); }, setError);

  const startEdit = useCallback((d: WoDetail) => {
    setF({ title: d.title, customer: d.customer ?? "", quantity: d.quantity?.toString() ?? "", notes: d.notes ?? "", workCompleted: d.workCompleted ?? "", signOff: d.signOffRequired, wi: d.workInstruction?.id ?? "", form: d.validationForm?.id ?? "", priority: d.priority, dueDate: d.dueDate ?? "", siteId: d.siteId ?? "", findings: d.findings ?? "", include8D: d.include8D, dateDiscovered: d.dateDiscovered ?? "", discoveredBy: d.discoveredBy ?? "", purchaseOrder: d.purchaseOrder ?? "", qtyAffected: d.qtyAffected?.toString() ?? "", warrantyClaim: d.warrantyClaim ?? "", recallNumber: d.recallNumber ?? "", repairMethod: d.repairMethod ?? "" });
    setPart(null); setPartCleared(false); setEditing(true);
  }, []);
  useEffect(() => { if (w && w.id === id && params.get("edit") === "1" && can("wo.edit") && !editing) { startEdit(w); setParams({}, { replace: true }); } }, [w, params, can, editing, startEdit, setParams]);

  if (!w) return <section className="content">{error ? <div className="error">{error}</div> : <Loading label="Opening work order…" />}</section>;
  const open = ["New", "In work", "On hold"].includes(w.status);
  const mineRunning = w.card.running.some((r) => r.userId === me?.id);
  const onCrew = w.card.crew.some((c) => c.userId === me?.id);
  const full = (path: string, name: string) => { if (!openFull(path, name)) setError(BLOCKED); };
  const act = async (fn: () => Promise<unknown>) => { try { await fn(); setError(""); await load(); } catch (e) { setError((e as Error).message); } };

  const save = async () => {
    setSaving(true);
    try {
      const partId = part ? part.id : partCleared ? null : w.partId;
      await api(`/api/wo/${w.id}`, { method: "PUT", body: { title: f.title, partId, partNumber: part?.partNumber ?? null, customer: f.customer.trim() || null, quantity: f.quantity ? Number(f.quantity) : null, notes: f.notes.trim() || null, workCompleted: f.workCompleted.trim() || null, signOffRequired: f.signOff, workInstructionId: f.wi || null, validationFormId: f.form || null, priority: f.priority, dueDate: f.dueDate || null, siteId: f.siteId || null, findings: f.findings.trim() || null, include8D: f.include8D, found: { dateDiscovered: f.dateDiscovered || null, discoveredBy: f.discoveredBy.trim() || null, purchaseOrder: f.purchaseOrder.trim() || null, qtyAffected: f.qtyAffected ? Number(f.qtyAffected) : null, warrantyClaim: f.warrantyClaim.trim() || null, recallNumber: f.recallNumber.trim() || null, repairMethod: f.repairMethod.trim() || null } } });
      setEditing(false); setError(""); await load();
    } catch (e) { setError((e as Error).message); } finally { setSaving(false); }
  };

  const addFiles = (files: FileList | File[]) => act(async () => {
    const fd = new FormData(); [...files].forEach((x) => fd.append("files", x));
    const r = await upload<{ results: { name: string; outcome: string; message: string | null }[] }>(`/api/wo/${w.id}/files`, fd);
    const bad = r.results.filter((x) => x.outcome !== "created");
    if (bad.length) throw new Error(bad.map((b) => `${b.name}: ${b.message}`).join(" "));
  });
  const total = totalSeconds(w.card, now);
  const guided = w.kind === "fai" && open;
  const hasClocked = mineRunning || w.time.some((t) => t.userId === me?.id);
  // Step 1 of the FAI panel already shows the big "Clock on job" button.
  const needsClockStep = guided && w.status !== "On hold" && !(w.filledForm ? w.time.length > 0 : hasClocked);
  const guideDrawing = w.drawings?.[0] ?? w.drawing;

  return (
    <section className="content wo-record">
      <nav className="crumbs no-print"><Link to="/">Shop Floor</Link><span><i>/</i><Link to="/work-orders">Work orders</Link></span><span><i>/</i><a>{w.number}</a></span></nav>
      {error && <div className="error" onClick={() => setError("")}>{error}</div>}

      {guided && !editing && (
        <FaiSteps w={w} drawing={guideDrawing} mine={hasClocked}
          onClockOn={mineRunning ? undefined : () => post(w, "start")}
          onResume={can("wo.work") || can("wo.edit") ? () => post(w, "resume") : undefined}
          onOpenForm={() => full(`/view/wo/${w.id}/form`, `form-${w.id}`)}
          onOpenDrawing={(d) => full(`/view/wo/${w.id}/drawing?drawingId=${d.id}`, `dwg-${w.id}-${d.id}`)}
          onClose={can("wo.close") ? () => ask("close", w) : undefined} />
      )}

      <article className={`record wo-head c-${w.typeColor}`}>
        <div className="record-head">
          <div>
            <div className="record-kind"><span className={`typetag c-${w.typeColor}`}>{w.typeName}</span> <span className={`wstat s-${w.status.replace(/ /g, "-").toLowerCase()}`}>{w.status}</span>
              {(w.signOffRequired || w.signedOffAt) && <span className={`so${w.signedOffAt ? " ok" : ""}`}>{w.signedOffAt ? "Signed off" : "Sign-off needed"}</span>}</div>
            <h1 className="record-title mono">{w.number}{can("wo.edit") && <button className="mini ghost no-print" onClick={() => setRenumber(w.number)}>Edit number</button>}</h1>
            <div className="record-sub">{w.title}</div>
          </div>
          <div className="wo-clock">
            <small>Time on this order</small>
            <b className={`mono${w.card.running.length ? " live" : ""}`}>{clock(total)}</b>
            <span>{w.card.running.length ? `${w.card.running.length} clocked on now` : `${w.time.length} entries`}</span>
          </div>
          <RecordBar editing={editing} saving={saving} canEdit={can("wo.edit") && open} canDelete={can("wo.delete")} recordName={`work order ${w.number}`}
            deleteReason={w.card.hasTime ? HAS_TIME : undefined}
            onEdit={() => startEdit(w)} onSave={save} onCancel={() => (editing ? setEditing(false) : navigate(-1))}
            onDelete={async () => { try { await api(`/api/wo/${w.id}`, { method: "DELETE" }); navigate("/work-orders"); } catch (e) { setError((e as Error).message); } }} />
        </div>

        {w.status === "On hold" && <div className="banner hold">On hold: {w.holdReason}</div>}
        {renumber !== null && (
          <Modal title="Edit number" onClose={() => setRenumber(null)}
            actions={<button className="rb primary" disabled={!renumber.trim()} onClick={() => act(async () => { await api(`/api/wo/${w.id}/number`, { method: "PUT", body: { number: renumber.trim() } }); setRenumber(null); })}>Save</button>}>
            <div className="fields"><label>Number <small>your own number, exactly as your company writes it</small><input className="mono" maxLength={200} value={renumber} onChange={(e) => setRenumber(e.target.value)} autoFocus /></label></div>
            <p className="muted">Two work orders can't share a number. The change is kept in the audit trail with the old and new number.</p>
          </Modal>
        )}
        {w.status === "Cancelled" && <div className="banner cancel">Cancelled by {w.cancelledByName} · {w.cancelledAt && fmtDate(w.cancelledAt)} · {w.cancelReason}</div>}
        {w.status === "Closed" && <div className="banner closed">Closed by <b>{w.closedByName}</b> · {w.closedAt && fmtDate(w.closedAt)}{w.closeNote && ` · ${w.closeNote}`}</div>}
        {w.status === "FAI review" && <div className="banner hold">Failed FAI result, waiting for engineering review{w.faiResultNote && ` · ${w.faiResultNote}`}</div>}
        {w.status === "FAI not accepted" && <div className="banner cancel">FAI result not accepted by <b>{w.faiDecidedByName}</b> · {w.faiDecidedAt && fmtDate(w.faiDecidedAt)} · {w.faiDecisionNote}</div>}

        {/* While an FAI order is being guided, the step panel above holds the main button, so this row doesn't repeat it. */}
        <div className="wo-actions no-print">
          {["New", "In work"].includes(w.status) && !mineRunning && !needsClockStep && <button className={guided ? "btn" : "btn primary"} onClick={() => post(w, "start")}>{w.card.crew.length === 0 || onCrew ? "Clock on job" : "Join"}</button>}
          {mineRunning && <PauseButtons onDone={load} onError={setError} />}
          {mineRunning && <button className="btn stop" onClick={() => post(w, "stop")}>Clock off job</button>}
          {w.status === "On hold" && !guided && (can("wo.work") || can("wo.edit")) && <button className="btn primary" onClick={() => post(w, "resume")}>Resume</button>}
          {["New", "In work"].includes(w.status) && (can("wo.work") || can("wo.edit")) && <button className="btn" onClick={() => ask("hold", w)}>Hold</button>}
          {w.signOffRequired && !w.signedOffAt && open && can("wo.signoff") && <button className="btn approve" onClick={() => ask("signoff", w)}>Sign off</button>}
          {open && !guided && can("wo.close") && <button className="btn" onClick={() => ask("close", w)}>Close order</button>}
          {w.status === "FAI review" && can("fai.review") && <button className="btn approve" onClick={() => ask("fai-concession", w)}>Pass with concession</button>}
          {w.status === "FAI review" && can("fai.review") && <button className="btn" onClick={() => ask("fai-reject", w)}>Not accepted</button>}
          {["Closed", "Cancelled", "FAI not accepted"].includes(w.status) && can("wo.close") && <button className="btn" onClick={() => post(w, "reopen")}>Reopen</button>}
          {w.ncr && <Link className="btn" to={`/m/ncr/${w.ncr.id}`}>{w.ncr.number}</Link>}
          <span className="spacer" />
          <Menu label="More" className="btn ghost">
            {open && guided && can("wo.close") && <button type="button" onClick={() => ask("close", w)}>Close order</button>}
            <button type="button" onClick={() => window.open(`/view/wo/${w.id}/traveler`, `trav-${w.id}`)}>Print traveler</button>
            {can("wo.create") && <button type="button" onClick={() => act(async () => { const r = await api<{ id: string }>(`/api/wo/${w.id}/duplicate`, { method: "POST" }); navigate(`/work-orders/${r.id}`); })}>Duplicate</button>}
            {can("ncr.create") && !w.ncr && <button type="button" onClick={() => act(async () => { const n = await api<{ id: string }>(`/api/wo/${w.id}/${w.kind === "fai" ? "fai-ncr" : "ncr"}`, { method: "POST" }); navigate(`/m/ncr/${n.id}`); })}>Raise NCR</button>}
            {w.signedOffAt && open && can("wo.signoff") && <button type="button" onClick={() => act(() => api(`/api/wo/${w.id}/signoff`, { method: "DELETE" }))}>Undo sign-off</button>}
            {open && can("wo.cancel") && <button type="button" className="danger-text" onClick={() => ask("cancel", w)}>Cancel order</button>}
          </Menu>
        </div>

        {editing ? (
          <div className="fields two">
            <label className="span2">Description<input value={f.title} onChange={(e) => setF({ ...f, title: e.target.value })} /></label>
            <label>Part
              {part || partCleared || !w.partId ? <PartPicker value={part} onPick={(p) => { setPart(p); setPartCleared(!p); }} />
                : <div className="picked"><b className="mono">{w.partNumber}</b><span>{w.partDescription}</span><button type="button" className="mini ghost" onClick={() => setPartCleared(true)}>Change</button></div>}
              {w.kind === "fai" && (part || partCleared) && <small className="hint">Changing the part brings in that part's linked drawing (or none).</small>}
            </label>
            <label>Customer<input value={f.customer} onChange={(e) => setF({ ...f, customer: e.target.value })} /></label>
            <label>Quantity<input type="number" min="0" value={f.quantity} onChange={(e) => setF({ ...f, quantity: e.target.value })} /></label>
            {w.kind === "repair" && <label>Work instruction<WiSelect value={f.wi} onChange={(v) => setF({ ...f, wi: v })} /></label>}
            {w.kind === "fai" && <label>Validation form<FormSelect value={f.form} onChange={(v) => setF({ ...f, form: v })} partId={part ? part.id : partCleared ? null : w.partId} /></label>}
            <label>Priority<select value={f.priority} onChange={(e) => setF({ ...f, priority: e.target.value })}>{(priorities.length ? priorities : [f.priority]).map((p) => <option key={p}>{p}</option>)}</select></label>
            <label>Due date <small>optional</small><input type="date" value={f.dueDate} onChange={(e) => setF({ ...f, dueDate: e.target.value })} /></label>
            <AssignSiteFields showAssign={false} siteId={f.siteId} siteName={w.siteName} onSite={(v) => setF({ ...f, siteId: v })} />
            <label className="span2">Notes<textarea rows={3} value={f.notes} onChange={(e) => setF({ ...f, notes: e.target.value })} /></label>
            <label className="span2">Work completed <small>optional</small><textarea rows={3} value={f.workCompleted} onChange={(e) => setF({ ...f, workCompleted: e.target.value })} /></label>
            <label className="span2">Findings <small>optional · good or bad</small><textarea rows={3} value={f.findings} onChange={(e) => setF({ ...f, findings: e.target.value })} /></label>
            <label>Date discovered <small>optional</small><input type="date" value={f.dateDiscovered} onChange={(e) => setF({ ...f, dateDiscovered: e.target.value })} /></label>
            <label>Discovered by <small>optional</small><input value={f.discoveredBy} maxLength={200} onChange={(e) => setF({ ...f, discoveredBy: e.target.value })} /></label>
            <label>PO <small>optional</small><input value={f.purchaseOrder} maxLength={100} onChange={(e) => setF({ ...f, purchaseOrder: e.target.value })} /></label>
            <label>Quantity affected <small>optional</small><input type="number" min="0" value={f.qtyAffected} onChange={(e) => setF({ ...f, qtyAffected: e.target.value })} /></label>
            <label>Warranty claim # <small>optional</small><input value={f.warrantyClaim} maxLength={100} onChange={(e) => setF({ ...f, warrantyClaim: e.target.value })} /></label>
            <label>Recall # <small>optional</small><input value={f.recallNumber} maxLength={100} onChange={(e) => setF({ ...f, recallNumber: e.target.value })} /></label>
            <label className="span2">Repair method <small>optional</small><textarea rows={2} value={f.repairMethod} maxLength={1000} onChange={(e) => setF({ ...f, repairMethod: e.target.value })} /></label>
            {w.kind !== "fai" && <label className="switch-row span2"><input type="checkbox" checked={f.include8D} onChange={(e) => setF({ ...f, include8D: e.target.checked })} /><span className="switch" aria-hidden /><span><b>Include 8D Report</b><small>Attach the Excel, Word or PDF file in this order's files, now or later.</small></span></label>}
            <label className="switch-row span2"><input type="checkbox" checked={f.signOff} onChange={(e) => setF({ ...f, signOff: e.target.checked })} /><span className="switch" aria-hidden /><span><b>Include sign-off on this order</b><small>Off unless turned on.</small></span></label>
          </div>
        ) : (
          <dl className="props">
            <dt>Part</dt><dd>{w.partNumber ? <><b className="mono">{w.partNumber}</b><Copy value={w.partNumber} label="part number" />{w.partDescription && ` · ${w.partDescription}`}</> : "—"}</dd>
            <dt>Project</dt><dd>{w.project ? (can("projects.view") ? <Link to={`/projects/${w.project.id}`}>{w.project.name}</Link> : w.project.name) : "—"}</dd>
            <dt>Customer</dt><dd>{w.customer ?? "—"}</dd>
            <dt>Quantity</dt><dd>{w.quantity ?? "—"}</dd>
            <dt>Priority</dt><dd><span className={`prio p-${w.priority.toLowerCase()}`}>{w.priority}</span></dd>
            <dt>Due</dt><dd>{w.dueDate ? <DueTag item={w} /> : "—"}</dd>
            <dt>Site</dt><dd>{w.siteName ?? "—"}</dd>
            {w.include8D && <><dt>8D Report</dt><dd>{w.files.filter((x) => /8d/i.test(x.name)).map((x) => <Link key={x.id} to={`/files/file/${x.id}`} className="mono">{x.name} </Link>)}{!w.files.some((x) => /8d/i.test(x.name)) && "Included · attach it in Files below"}</dd></>}
            <dt>Created</dt><dd>{fmtDate(w.createdAt)}{w.createdByName && ` · ${w.createdByName}`}</dd>
            {w.startedAt && <><dt>Started</dt><dd>{fmtDate(w.startedAt)}</dd></>}
            <dt>Sign-off</dt><dd>{!w.signOffRequired && w.signedOffAt ? <span className="sig">Completed and signed off by {w.signedOffByName} · {fmtDate(w.signedOffAt)}</span> : !w.signOffRequired && w.status === "Closed" && w.closedByName ? <span className="sig">Completed by {w.closedByName}{w.closedAt ? ` · ${fmtDate(w.closedAt)}` : ""}</span> : !w.signOffRequired ? "Signed off by the person who closes the order" : w.signedOffAt ? <span className="sig">Signed by {w.signedOffByName} · {fmtDate(w.signedOffAt)}{w.signOffNote && ` · ${w.signOffNote}`}</span> : "Needed before closing"}</dd>
            {w.notes && <><dt>Notes</dt><dd className="pre">{w.notes}</dd></>}
            {w.faiResult && <><dt>FAI result</dt><dd>{w.faiResult}{w.faiDisposition && w.faiDisposition !== w.faiResult && ` · ${w.faiDisposition}`}{w.faiConcessionReason && ` (${w.faiConcessionReason})`}{w.faiResultByName && ` · picked by ${w.faiResultByName}`}{w.faiResultAt && ` · ${fmtDate(w.faiResultAt)}`}{w.faiResultNote && ` · ${w.faiResultNote}`}</dd></>}
            {w.faiDecidedByName && <><dt>FAI decision</dt><dd>{w.faiDisposition} · {w.faiDecidedByName}{w.faiDecidedAt && ` · ${fmtDate(w.faiDecidedAt)}`} · {w.faiDecisionNote}</dd></>}
            <dt>Work completed</dt><dd className="pre">{w.workCompleted ?? "—"}</dd>
            <dt>Findings</dt><dd className="pre">{w.findings ?? "—"}</dd>
            {w.dateDiscovered && <><dt>Date discovered</dt><dd>{fmtYmd(w.dateDiscovered)}</dd></>}
            {w.discoveredBy && <><dt>Discovered by</dt><dd>{w.discoveredBy}</dd></>}
            {w.purchaseOrder && <><dt>PO</dt><dd>{w.purchaseOrder}</dd></>}
            {w.qtyAffected !== null && w.qtyAffected !== undefined && <><dt>Quantity affected</dt><dd>{w.qtyAffected}</dd></>}
            {w.warrantyClaim && <><dt>Warranty claim #</dt><dd>{w.warrantyClaim}</dd></>}
            {w.recallNumber && <><dt>Recall #</dt><dd>{w.recallNumber}</dd></>}
            {w.repairMethod && <><dt>Repair method</dt><dd className="pre">{w.repairMethod}</dd></>}
          </dl>
        )}
      </article>

      {(() => {
        const drawings: WoDrawing[] = w.drawings?.length ? w.drawings : w.drawing ? [w.drawing] : [];
        const have = new Set(drawings.map((d) => d.id));
        const partDrawings = w.partDrawings ?? [];
        const choose = hasJinboAndSensen(partDrawings);
        const quick = partDrawings.filter((d) => !have.has(d.id));
        const canLink = can("wo.edit") && open;
        const openDwg = (d: WoDrawing) => full(`/view/wo/${w.id}/drawing?drawingId=${d.id}`, `dwg-${w.id}-${d.id}`);
        const unlink = (d: WoDrawing) => { if (confirm(`Unlink drawing ${d.number} from this order? The drawing itself is not changed.`)) act(() => api(`/api/wo/${w.id}/drawings/${d.id}`, { method: "DELETE" })); };
        const useVendor = (d: { id: string; source?: string | null; vendor?: string | null }) => act(async () => {
          const src = drawingSource(d)?.toLowerCase();
          const drop = drawings.filter((x) => {
            const s = drawingSource(x)?.toLowerCase();
            return (src === "jinbo" && s === "sensen") || (src === "sensen" && s === "jinbo");
          });
          for (const x of drop) await api(`/api/wo/${w.id}/drawings/${x.id}`, { method: "DELETE" });
          if (!have.has(d.id)) await api(`/api/wo/${w.id}/drawings`, { method: "POST", body: { drawingId: d.id } });
        });
        return (
        <>
          <div className="section-label">Linked documents <small>each opens full screen in its own window</small>
            {canLink && <button className="mini" onClick={() => setPickingDwg(true)}>Link a drawing</button>}</div>
          {canLink && choose && <VendorChoice drawings={partDrawings} linkedIds={have} onPick={useVendor} />}
          <div className="doc-tiles">
            {drawings.map((d) => (
              d.revisionId
                ? <div key={d.id} className="doc-tile-wrap">
                    <button className="doc-tile dwg" onClick={() => openDwg(d)}>
                      <span className="dt-kind">Drawing</span><SourceBadge source={drawingSource(d)} /><b className="mono">{d.number}</b><span>Rev {d.revision}{d.status && ` · ${d.status}`}</span>
                      <small>{[d.folderPath, d.fileName].filter(Boolean).join(" · ")}</small><em>Open full screen ↗</em></button>
                    {canLink && <button className="mini ghost" onClick={() => unlink(d)}>Unlink</button>}
                  </div>
                : <div key={d.id} className="doc-tile empty"><span className="dt-kind">Drawing</span><SourceBadge source={drawingSource(d)} /><b className="mono">{d.number}</b><small>{d.folderPath ? `${d.folderPath} · ` : ""}That drawing has no revision file yet.</small>
                    {canLink && <button className="mini ghost" onClick={() => unlink(d)}>Unlink</button>}</div>
            ))}
            {drawings.length === 0 && (
              <div className="doc-tile empty"><span className="dt-kind">Drawing</span><b>None linked</b>
                <small>{canLink ? (choose ? "Pick Jinbo or Sensen above. Nothing is added until you do." : "Link one from the part's drawings or search the library. Nothing is added automatically.") : "None was linked to this order."}</small></div>
            )}
            {canLink && !choose && quick.length > 0 && quick.map((d) => (
              <button key={d.id} type="button" className="doc-tile empty" onClick={() => act(() => api(`/api/wo/${w.id}/drawings`, { method: "POST", body: { drawingId: d.id } }))}>
                <span className="dt-kind">On the part</span><SourceBadge source={drawingSource(d)} /><b className="mono">{d.drawingNumber}</b>
                <span>{d.revision ? `Rev ${d.revision}` : "No revision file yet"}{d.folderPath ? ` · ${d.folderPath}` : ""}</span>
                <em>Add to this order</em></button>
            ))}
            {w.kind === "fai" && (
              w.validationForm
                ? <button className="doc-tile form" onClick={() => full(`/view/wo/${w.id}/form`, `form-${w.id}`)}>
                    <span className="dt-kind">Validation form</span><b>{w.validationForm.title}</b>
                    <span>{w.filledForm ? `Filled copy · version ${w.filledForm.version}` : `Blank ${w.validationForm.name} — opening starts this order's copy`}</span>
                    <small>{w.filledForm?.updatedByName ? `Last saved by ${w.filledForm.updatedByName} · ${fmtDate(w.filledForm.updatedAt)}` : "The blank is never written to."}</small>
                    <em>{w.filledForm ? "Open filled copy ↗" : "Fill in full screen ↗"}</em></button>
                : <div className="doc-tile empty"><span className="dt-kind">Validation form</span><b>None linked</b><small>{can("wo.edit") ? "Edit the order to pick one." : "None was picked."}</small></div>
            )}
            {w.kind === "fai" && w.validationForm && w.filledForm && <Link className="doc-tile-link no-print" to={`/forms/filled/${w.filledForm.filledId}`}>Form record: mark complete or view</Link>}
            {w.kind === "repair" && (
              w.workInstruction
                ? <button className="doc-tile wi" onClick={() => full(`/view/wo/${w.id}/wi`, `wi-${w.id}`)}>
                    <span className="dt-kind">Work instruction</span><b className="mono">{w.workInstruction.number}</b><span>{w.workInstruction.title}</span>
                    <small>Rev {w.workInstruction.revision} · {w.workInstruction.status}</small><em>Open full screen ↗</em></button>
                : <div className="doc-tile empty"><span className="dt-kind">Work instruction</span><b>Not included</b><small>{can("wo.edit") ? "Edit the order to attach one." : ""}</small></div>
            )}
          </div>
          {pickingDwg && <PickWoDrawing exclude={have} onClose={() => setPickingDwg(false)}
            onPick={async (d) => { await act(() => api(`/api/wo/${w.id}/drawings`, { method: "POST", body: { drawingId: d.id } })); setPickingDwg(false); }} />}
        </>
        );
      })()}

      {w.kind === "repair" && (
        <>
          <div className="section-label">Parts list <span className="count">{w.parts.length}</span>
            {lines === null && can("wo.edit") && open && <button className="mini" onClick={() => setLines(w.parts.map((p) => ({ ...p })))}>Edit parts list</button>}</div>
          {lines === null ? <PartsListView lines={w.parts} /> : (
            <>
              <PartsListEditor lines={lines} onChange={setLines} />
              <div className="form-actions">
                <button className="btn primary" onClick={() => act(async () => { await api(`/api/wo/${w.id}/parts`, { method: "PUT", body: cleanLines(lines) }); setLines(null); })}>Save parts list</button>
                <button className="btn ghost" onClick={() => setLines(null)}>Cancel</button>
              </div>
            </>
          )}
        </>
      )}

      <div className="wo-cols">
        <div>
          <div className="section-label">Crew <span className="count">{w.card.crew.length}</span></div>
          <div className="crew">
            {w.card.crew.length === 0 && <div className="muted">Nobody has worked this order yet.</div>}
            {w.card.crew.map((c) => {
              const run = w.card.running.find((r) => r.userId === c.userId);
              return (
                <div key={c.userId} className={`crew-row${run ? " live" : ""}`}>
                  <i><Face id={c.userId} name={c.userName} /></i><b>{c.userName}</b>
                  <span className="mono">{run ? clock((now - Date.parse(run.startedAt)) / 1000) : hours(w.time.filter((t) => t.userId === c.userId && t.endedAt).reduce((a, t) => a + (Date.parse(t.endedAt!) - Date.parse(t.startedAt)) / 1000, 0))}</span>
                  {can("wo.edit") && !w.time.some((t) => t.userId === c.userId) && <button className="mini ghost" onClick={() => act(() => api(`/api/wo/${w.id}/crew/${c.userId}`, { method: "DELETE" }))}>Remove</button>}
                </div>
              );
            })}
            {w.closedByName && <div className="crew-row closer"><i>✓</i><b>{w.closedByName}</b><span>closed it</span></div>}
            {can("wo.edit") && open && (
              <select className="assign" value="" onChange={(e) => e.target.value && act(() => api(`/api/wo/${w.id}/crew`, { method: "POST", body: { userId: e.target.value } }))}>
                <option value="">+ Assign someone…</option>
                {people.filter((p) => !w.card.crew.some((c) => c.userId === p.id)).map((p) => <option key={p.id} value={p.id}>{p.displayName}</option>)}
              </select>
            )}
          </div>
        </div>
        <div>
          <div className="section-label">Time <span className="count">{hours(total)}</span></div>
          <table className="grid-table compact">
            <thead><tr><th>Person</th><th>Start</th><th>End</th><th className="num">Hours</th></tr></thead>
            <tbody>
              {w.time.length === 0 && <tr className="static"><td colSpan={4} className="muted">No time yet.</td></tr>}
              {w.time.map((t) => <tr key={t.id} className="static"><td>{t.userName}{t.source === "manual" && <small className="tagm">added</small>}</td><td>{fmtDate(t.startedAt)}</td><td>{t.endedAt ? fmtDate(t.endedAt) : <b className="live-t">running</b>}</td><td className="num mono">{(((t.endedAt ? Date.parse(t.endedAt) : now) - Date.parse(t.startedAt)) / 3600000).toFixed(2)}</td></tr>)}
            </tbody>
          </table>
        </div>
      </div>

      <TesterFilesPanel workOrderId={w.id} canAdd={can("wo.work")} canEdit={can("wo.edit")} onChange={load} />

      <CrewSessions workOrderId={w.id} canAdd={(can("wo.work") || can("wo.edit") || can("time.manage")) && open} onChange={load} />

      <div className="section-label">Files on this order <span className="count">{w.files.length}</span></div>
      <div className={`wo-files${drop ? " drop" : ""}`}
        onDragOver={(e) => { if (can("wo.work") && e.dataTransfer.types.includes("Files")) { e.preventDefault(); setDrop(true); } }}
        onDragLeave={() => setDrop(false)}
        onDrop={(e) => { e.preventDefault(); setDrop(false); if (can("wo.work") && e.dataTransfer.files.length) addFiles(e.dataTransfer.files); }}>
        {w.files.length === 0 && <div className="muted">No files yet. Filled forms land here.{can("wo.work") && " Drop files here to attach them."}</div>}
        {w.files.map((x) => (
          <div key={x.id} className="wo-file">
            <span className={`ftype ${typeBadge(x.extension).tone}`}>{typeBadge(x.extension).label}</span>
            <button className="linkish" onClick={() => full(`/view/wo-file/${x.id}`, `file-${x.id}`)}>{x.name}</button>
            <small>v{x.version} · {fmtSize(x.size)} · {x.updatedByName ?? ""} {fmtDate(x.updatedAt)}</small>
            <a className="mini" href={`/api/wo-files/${x.id}/content`}>Download</a>
            {can("wo.edit") && <button className="mini ghost" onClick={() => { if (confirm(`Delete ${x.name} from this order?`)) act(() => api(`/api/wo-files/${x.id}`, { method: "DELETE" })); }}>Delete</button>}
          </div>
        ))}
        {can("wo.work") && <label className="btn ghost attach">+ Attach files<input type="file" multiple hidden onChange={(e) => e.target.files && addFiles(e.target.files)} /></label>}
      </div>
      {can("messages.use") && <WoChat key={w.id} workOrderId={w.id} />}
      {dialog}
      <ChangeHistory type="work-order" id={w.id} />
    </section>
  );
}
