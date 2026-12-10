import { useCallback, useEffect, useState } from "react";
import { Link, useNavigate } from "react-router-dom";
import { api } from "./api";
import { useAuth } from "./auth";
import { useDropdown } from "./dropdowns";
import { clock, type PartPick } from "./wo";
import { Modal } from "../components/Modal";
import { PartPicker, WiSelect } from "../pages/wo/Pickers";

/** Tells the day strip and job clocks to refresh after a clock change anywhere on the page. */
export const clockChanged = () => window.dispatchEvent(new Event("torqd:clock"));

let prioCache: Promise<string[]> | null = null;
export function usePriorities(): string[] {
  const [list, setList] = useState<string[]>([]);
  useEffect(() => { (prioCache ??= api<string[]>("/api/lists/priorities").catch(() => { prioCache = null; return []; })).then(setList); }, []);
  return list;
}
export const forgetPriorities = () => { prioCache = null; };

export function usePeople(): { id: string; displayName: string }[] {
  const [people, setPeople] = useState<{ id: string; displayName: string }[]>([]);
  useEffect(() => { api<{ id: string; displayName: string }[]>("/api/wo/people").then(setPeople).catch(() => setPeople([])); }, []);
  return people;
}

export function useSites(): { id: string; name: string }[] {
  const [sites, setSites] = useState<{ id: string; name: string }[]>([]);
  useEffect(() => { api<{ id: string; name: string }[]>("/api/sites/options").then(setSites).catch(() => setSites([])); }, []);
  return sites;
}

/** Assign to and Site. Both optional. Options come from the people list and the sites list; nothing is filled in. */
export function AssignSiteFields({ assignTo, siteId, onAssign, onSite, showAssign = true, assignName, siteName }: {
  assignTo?: string; siteId: string; onAssign?: (id: string) => void; onSite: (id: string) => void; showAssign?: boolean; assignName?: string | null; siteName?: string | null;
}) {
  const people = usePeople();
  const sites = useSites();
  return <>
    {showAssign && <label>Assign to <small>optional</small>
      <select aria-label="Assign to" value={assignTo ?? ""} onChange={(e) => onAssign?.(e.target.value)}>
        <option value="">Unassigned</option>
        {people.map((p) => <option key={p.id} value={p.id}>{p.displayName}</option>)}
        {assignTo && !people.some((p) => p.id === assignTo) && <option value={assignTo}>{assignName || "Assigned"}</option>}
      </select>
    </label>}
    <label>Site <small>optional</small>
      <select aria-label="Site" value={siteId} onChange={(e) => onSite(e.target.value)}>
        <option value="">No site</option>
        {sites.map((s) => <option key={s.id} value={s.id}>{s.name}</option>)}
        {siteId && siteName && !sites.some((s) => s.id === siteId) && <option value={siteId}>{siteName}</option>}
      </select>
    </label>
  </>;
}

type Running = { workOrderId: string | null; source: string; activity: string | null; resumeWorkOrderId: string | null; resumeWorkOrderNumber: string | null; startedAt: string } | null;
type Day = { open: { inAt: string; workingLate?: boolean } | null; entries: { inAt: string; outAt: string | null; autoClosed?: boolean }[]; serverNow: string;
  autoEnd: { endsAt: string; closesAt: string; warnMinutes: number; canWorkLate: boolean } | null };
const clockTime = (iso: string) => new Date(iso).toLocaleTimeString("en-US", { hour: "numeric", minute: "2-digit", timeZone: "America/New_York" });

/** The strip at the top of every page: clock in or out for the day, and get back to the job after a break or lunch. */
export function MyDay() {
  const [day, setDay] = useState<Day | null>(null);
  const [running, setRunning] = useState<Running>(null);
  const [now, setNow] = useState(Date.now());
  const [error, setError] = useState("");
  const load = useCallback(async () => {
    try {
      setDay(await api<Day>("/api/day"));
      setRunning((await api<{ running: Running }>("/api/time/running")).running);
    } catch { /* the strip stays as it was */ }
  }, []);
  useEffect(() => {
    load();
    const t = setInterval(() => setNow(Date.now()), 1000); const p = setInterval(load, 30000);
    window.addEventListener("torqd:clock", load);
    return () => { clearInterval(t); clearInterval(p); window.removeEventListener("torqd:clock", load); };
  }, [load]);
  const act = async (path: string) => { try { await api(path, { method: "POST" }); setError(""); await load(); clockChanged(); } catch (e) { setError((e as Error).message); } };
  if (!day) return null;
  const secs = day.entries.reduce((a, e) => a + ((e.outAt ? Date.parse(e.outAt) : now) - Date.parse(e.inAt)) / 1000, 0);
  const paused = running?.source === "pause" ? running : null;
  // Only when Admin turned on "End the day automatically": a warning before the end time, with Working late.
  const ae = day.open ? day.autoEnd : null;
  const warn = ae && !day.open?.workingLate && ae.canWorkLate && now >= Date.parse(ae.endsAt) - ae.warnMinutes * 60000;
  const autoClosed = !day.open && day.entries.length > 0 && day.entries[day.entries.length - 1].autoClosed ? day.entries[day.entries.length - 1] : null;
  return (
    <div className="myday no-print">
      {day.open
        ? <><span className="dot on" /><span>Clocked in for the day · <b className="mono">{clock(secs)}</b></span><button className="btn ghost" onClick={() => act("/api/day/out")}>Clock out for the day</button></>
        : <><span className="dot" /><span>Not clocked in for the day{secs > 0 && <> · <b className="mono">{clock(secs)}</b> today</>}</span><button className="btn primary" onClick={() => act("/api/day/in")}>Clock in for the day</button></>}
      {ae && day.open?.workingLate && <span className="paused">Working late · the day clock closes at <b>{clockTime(ae.closesAt)}</b></span>}
      {warn && ae && <span className="paused">The day clock ends at <b>{clockTime(ae.endsAt)}</b>
        <button className="btn primary" onClick={() => act("/api/day/working-late")}>Working late</button></span>}
      {autoClosed?.outAt && <span className="muted small">The day clock closed itself at {clockTime(autoClosed.outAt)}.</span>}
      {paused && <span className="paused">On {paused.activity?.toLowerCase()} · <b className="mono">{clock((now - Date.parse(paused.startedAt)) / 1000)}</b>
        {paused.resumeWorkOrderId && <> from <Link to={`/work-orders/${paused.resumeWorkOrderId}`}>{paused.resumeWorkOrderNumber}</Link></>}
        <button className="btn primary" onClick={() => act("/api/time/resume")}>Resume job</button></span>}
      {error && <span className="error-inline" onClick={() => setError("")}>{error}</span>}
    </div>
  );
}

/** Pause job (Break) and Pause job (Lunch), shown while you're clocked on a job. */
export function PauseButtons({ onDone, onError }: { onDone: () => void; onError: (m: string) => void }) {
  const pause = async (reason: "Break" | "Lunch") => {
    try { await api("/api/time/pause", { method: "POST", body: { reason } }); clockChanged(); onDone(); } catch (e) { onError((e as Error).message); }
  };
  return <>
    <button className="btn" onClick={() => pause("Break")}>Pause job (Break)</button>
    <button className="btn" onClick={() => pause("Lunch")}>Pause job (Lunch)</button>
  </>;
}

export type InspectionDetail = {
  id: string; number: string; partId: string | null; partNumber: string | null; partDescription: string | null; quantity: number | null; reason: string | null; requirement: string | null;
  requestedDate: string | null; priority: string; status: string; requestedByName: string; assignedUserId: string | null; assignedUserName: string | null; projectId: string | null;
  siteId: string | null; siteName: string | null;
  include8D: boolean; workOrderId: string | null; workOrderNumber: string | null; workInstructionId: string | null; createdAt: string; updatedAt: string; updatedByName: string | null;
  inspectionType: string | null; aql: boolean;
  report: { lot: string | null; lotSize: number | null; sampleSize: number | null; acceptNumber: number | null; rejectNumber: number | null; defectsFound: number | null; criticalDefects: number | null; majorDefects: number | null; minorDefects: number | null; result: string | null; lines: { id: string; parameter: string | null; specification: string | null; actual: string | null; result: string | null }[] };
  productLine: { id: string; name: string } | null; ncr: { id: string; number: string } | null;
  workInstruction: { id: string; number: string; title: string; instructionType?: string | null } | null; project: { id: string; name: string } | null;
};

/** The inspection request form, new or edit. */
export function InspectionForm({ start, initialType, onClose, onSaved }: { start?: InspectionDetail; initialType?: string; onClose: () => void; onSaved: (id: string) => void }) {
  const priorities = usePriorities();
  const types = useDropdown("inspection-types");
  const [part, setPart] = useState<PartPick | null>(null);
  const [keepPart, setKeepPart] = useState(!!start?.partId);
  const [f, setF] = useState({ quantity: start?.quantity?.toString() ?? "", reason: start?.reason ?? "", requirement: start?.requirement ?? "", wi: start?.workInstructionId ?? "",
    date: start?.requestedDate ?? "", priority: start?.priority ?? "Normal", projectId: start?.projectId ?? "", include8D: start?.include8D ?? false, inspectionType: start?.inspectionType ?? initialType ?? "",
    assignedUserId: start?.assignedUserId ?? "", siteId: start?.siteId ?? "" });
  const [projects, setProjects] = useState<{ id: string; name: string }[]>([]);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  useEffect(() => { api<{ id: string; name: string }[]>("/api/projects/pick?open=true").then(setProjects).catch(() => setProjects([])); }, []);
  const partId = part?.id ?? (keepPart ? start?.partId ?? null : null);
  const save = async () => {
    setBusy(true); setError("");
    try {
      const body = { partId, partNumber: part?.partNumber ?? (keepPart ? start?.partNumber : null) ?? null, quantity: f.quantity ? Number(f.quantity) : null, reason: f.reason.trim() || null,
        requirement: f.requirement.trim() || null, workInstructionId: f.wi || null, requestedDate: f.date || null, priority: f.priority, projectId: f.projectId || null, include8D: f.include8D, inspectionType: f.inspectionType || null,
        assignedUserId: f.assignedUserId || null, siteId: f.siteId || null };
      if (start) { await api(`/api/inspections/${start.id}`, { method: "PUT", body }); onSaved(start.id); }
      else { const r = await api<{ id: string }>("/api/inspections", { method: "POST", body }); onSaved(r.id); }
    } catch (e) { setError((e as Error).message); } finally { setBusy(false); }
  };
  return (
    <Modal wide title={start ? `Edit ${start.number}` : "New inspection request"} onClose={() => !busy && onClose()}
      actions={<button className="rb primary" disabled={busy || !partId} onClick={save}>{busy ? "Saving…" : start ? "Save" : "Send request"}</button>}>
      {error && <div className="error">{error}</div>}
      <div className="fields two">
        <label className="span2">Part
          {keepPart && start ? <div className="picked"><b className="mono">{start.partNumber}</b><span>{start.partDescription}</span><button type="button" className="mini ghost" onClick={() => setKeepPart(false)}>Change</button></div>
            : <PartPicker value={part} onPick={setPart} />}
        </label>
        <label>Type <small>optional</small><select value={f.inspectionType} onChange={(e) => setF({ ...f, inspectionType: e.target.value })}><option value="">None</option>{types.map((t) => <option key={t}>{t}</option>)}{f.inspectionType && !types.includes(f.inspectionType) && <option>{f.inspectionType}</option>}</select></label>
        <label>Quantity<input type="number" min="0" value={f.quantity} onChange={(e) => setF({ ...f, quantity: e.target.value })} /></label>
        <AssignSiteFields assignTo={f.assignedUserId} siteId={f.siteId} assignName={start?.assignedUserName} siteName={start?.siteName} onAssign={(v) => setF({ ...f, assignedUserId: v })} onSite={(v) => setF({ ...f, siteId: v })} />
        <label>Priority<select value={f.priority} onChange={(e) => setF({ ...f, priority: e.target.value })}>{(priorities.length ? priorities : [f.priority]).map((p) => <option key={p}>{p}</option>)}</select></label>
        <label className="span2">Reason<input maxLength={300} value={f.reason} onChange={(e) => setF({ ...f, reason: e.target.value })} /></label>
        <label className="span2">Requirement <small>optional · what to check</small><textarea rows={2} value={f.requirement} onChange={(e) => setF({ ...f, requirement: e.target.value })} /></label>
        <label>Work instruction <small>optional</small><WiSelect value={f.wi} onChange={(v) => setF({ ...f, wi: v })} /></label>
        <label>Needed by <small>optional</small><input type="date" value={f.date} onChange={(e) => setF({ ...f, date: e.target.value })} /></label>
        {projects.length > 0 && <label>Project <small>optional</small><select value={f.projectId} onChange={(e) => setF({ ...f, projectId: e.target.value })}><option value="">No project</option>{projects.map((p) => <option key={p.id} value={p.id}>{p.name}</option>)}</select></label>}
        <label className="switch-row span2"><input type="checkbox" checked={f.include8D} onChange={(e) => setF({ ...f, include8D: e.target.checked })} /><span className="switch" aria-hidden /><span><b>Include 8D Report</b><small>Attach it on the work order, now or later.</small></span></label>
      </div>
    </Modal>
  );
}

/** "New inspection request" quick button: opens the form right there. */
export function NewInspectionButton({ type, label, className }: { type?: string; label?: string; className?: string } = {}) {
  const { can } = useAuth();
  const navigate = useNavigate();
  const [open, setOpen] = useState(false);
  if (!can("inspections.create")) return null;
  return <>
    <button className={className ?? "btn"} onClick={() => setOpen(true)}>{label ?? "+ New inspection request"}</button>
    {open && <InspectionForm initialType={type} onClose={() => setOpen(false)} onSaved={(id) => { setOpen(false); if (can("inspections.view")) navigate(`/inspections/${id}`); }} />}
  </>;
}

/** Admin: the priority list used by work orders and inspection requests, highest first. */
export function PrioritiesEditor({ canEdit }: { canEdit: boolean }) {
  const [text, setText] = useState("");
  const [msg, setMsg] = useState("");
  useEffect(() => { api<string[]>("/api/lists/priorities").then((l) => setText(l.join("\n"))).catch(() => undefined); }, []);
  const save = async () => {
    try { const l = await api<string[]>("/api/lists/priorities", { method: "PUT", body: { items: text.split("\n") } }); setText(l.join("\n")); forgetPriorities(); setMsg("Saved."); }
    catch (e) { setMsg((e as Error).message); }
  };
  return (
    <div className="card prio-editor">
      <div className="section-label">Priorities <small>work orders and inspection requests · one per line, highest first</small></div>
      <textarea rows={5} value={text} disabled={!canEdit} onChange={(e) => { setText(e.target.value); setMsg(""); }} />
      {canEdit && <div className="row"><button className="btn primary" onClick={save}>Save priorities</button>{msg && <small className="muted">{msg}</small>}</div>}
    </div>
  );
}
