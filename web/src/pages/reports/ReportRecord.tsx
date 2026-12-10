import { useCallback, useEffect, useState } from "react";
import { Link, useNavigate, useParams, useSearchParams } from "react-router-dom";
import { api } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import { useTabTitle } from "../../lib/tabsContext";
import { openFull } from "../../lib/wo";
import { customRange, periodRange } from "../../lib/projects";
import { KINDS, kindLabel, monthRange, type Report, type ReportFilters, type ReportKind } from "../../lib/reports";
import { RecordBar } from "../../components/RecordBar";
import { CancelDialog } from "../projects/ProjectRecord";
import { ReportDoc } from "./ReportDoc";
import { ReportSchedulePanel } from "./ReportSchedule";
import { ShareDialog } from "../../components/ShareDialog";
import { fmtDate } from "../admin/AdminFrame";
import { ChangeHistory } from "../../components/ChangeHistory";
import { Loading } from "../../components/Skeleton";

type PeriodKind = "keep" | "day" | "week" | "month" | "custom";
type F = {
  title: string; periodKind: PeriodKind; periodDate: string; month: string; from: string; to: string; periodStart: string | null; periodEnd: string | null; periodLabel: string;
  filterTypeId: string; filterLineId: string; filterProjectId: string; filterUserId: string; filterStatus: string; notes: string; sections: string[];
};
const pad = (n: number) => String(n).padStart(2, "0");
const today = () => { const d = new Date(); return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}`; };
const thisMonth = () => { const d = new Date(); return `${d.getFullYear()}-${pad(d.getMonth() + 1)}`; };
const zone = () => Intl.DateTimeFormat().resolvedOptions().timeZone || "UTC";

function range(kind: ReportKind, f: F) {
  if (f.periodKind === "keep") return f.periodStart && f.periodEnd ? { start: new Date(f.periodStart), end: new Date(f.periodEnd), label: f.periodLabel } : null;
  if (kind === "monthly") return monthRange(f.month);
  if (f.periodKind === "custom") return customRange(f.from, f.to);
  return periodRange(f.periodKind, new Date(f.periodDate + "T12:00:00"));
}

export function ReportRecord() {
  const { id } = useParams();
  const isNew = id === undefined;
  const [params] = useSearchParams();
  const navigate = useNavigate();
  const { can } = useAuth();
  const [r, setR] = useState<Report | null>(null);
  const [kind, setKind] = useState<ReportKind>(() => (KINDS.some((k) => k.key === params.get("kind")) ? (params.get("kind") as ReportKind) : "monthly"));
  const [filters, setFilters] = useState<ReportFilters | null>(null);
  const [f, setF] = useState<F | null>(null);
  const [editing, setEditing] = useState(isNew);
  const [saving, setSaving] = useState(false);
  const [cancelling, setCancelling] = useState(false);
  const [sharing, setSharing] = useState(false);
  const [error, setError] = useState("");
  useTabTitle(isNew ? `New ${kindLabel(kind).toLowerCase()}` : r ? `${r.kindLabel} ${r.seq}` : undefined);

  const load = useCallback(() => (isNew ? Promise.resolve() : api<Report>(`/api/reports/${id}`).then((x) => { setR(x); setKind(x.kind); }).catch((e) => setError(e.message))), [id, isNew]);
  useEffect(() => { load(); }, [load]);
  useEffect(() => { api<ReportFilters>("/api/reports/filters").then(setFilters).catch((e) => setError(e.message)); }, []);
  useEffect(() => {
    if (isNew && filters && !f) setF({
      title: "", periodKind: kind === "monthly" ? "month" : "week", periodDate: today(), month: thisMonth(), from: "", to: "", periodStart: null, periodEnd: null, periodLabel: "",
      filterTypeId: "", filterLineId: "", filterProjectId: "", filterUserId: "", filterStatus: "", notes: "", sections: filters.sections[kind].filter((s) => s.on).map((s) => s.key),
    });
  }, [isNew, filters, f, kind]);

  const startEdit = () => {
    if (!r) return;
    setF({
      title: r.title, periodKind: "keep", periodDate: today(), month: thisMonth(), from: "", to: "", periodStart: r.periodStart, periodEnd: r.periodEnd, periodLabel: r.periodLabel,
      filterTypeId: r.filterTypeId ?? "", filterLineId: r.filterLineId ?? "", filterProjectId: r.filterProjectId ?? "", filterUserId: r.filterUserId ?? "", filterStatus: r.filterStatus ?? "",
      notes: r.notes ?? "", sections: r.sections,
    });
    setEditing(true);
  };
  const save = async () => {
    if (!f) return;
    const p = range(kind, f);
    if (!p) { setError("Pick the period."); return; }
    const body = {
      kind, title: f.title.trim() || `${kindLabel(kind)} · ${p.label}`, periodStart: p.start.toISOString(), periodEnd: p.end.toISOString(), periodLabel: p.label, timeZone: r?.timeZone ?? zone(),
      filterTypeId: f.filterTypeId || null, filterLineId: f.filterLineId || null, filterProjectId: f.filterProjectId || null, filterUserId: f.filterUserId || null, filterStatus: f.filterStatus || null,
      notes: f.notes, sections: f.sections,
    };
    setSaving(true);
    try {
      if (isNew) { const res = await api<{ id: string }>("/api/reports", { method: "POST", body }); navigate(`/reports/r/${res.id}`, { replace: true }); }
      else { await api(`/api/reports/${id}`, { method: "PUT", body }); setEditing(false); setError(""); await load(); }
    } catch (e) { setError((e as Error).message); } finally { setSaving(false); }
  };
  const act = async (fn: () => Promise<unknown>) => { try { await fn(); setError(""); await load(); } catch (e) { setError((e as Error).message); } };

  if (!isNew && !r) return <section className="content">{error ? <div className="error">{error}</div> : <Loading label="Opening report…" />}</section>;
  const active = isNew || r!.status === "Active";
  const k = KINDS.find((x) => x.key === kind)!;
  return (
    <section className="content wo-record rep-record">
      <nav className="crumbs no-print"><Link to="/reports">Reports</Link><span><i>/</i><Link to={k.path}>{k.label}</Link></span><span><i>/</i><a>{isNew ? "New" : `${r!.kindLabel} ${r!.seq}`}</a></span></nav>
      {error && <div className="error" onClick={() => setError("")}>{error}</div>}
      <article className="record wo-head no-print">
        <div className="record-head">
          <div>
            <div className="record-kind">{kindLabel(kind)} {r && <span className={`pstat s-${r.status.toLowerCase()}`}>{r.status}</span>}</div>
            <h1 className="record-title">{isNew ? `New ${kindLabel(kind).toLowerCase()}` : `${r!.kindLabel} ${r!.seq}`}</h1>
            {r && <div className="record-sub">{r.title} · {r.periodLabel}</div>}
          </div>
          <RecordBar editing={editing} isNew={isNew} saving={saving} canEdit={can("reports.edit") && active} canDelete={can("reports.delete")} recordName={r ? `${r.kindLabel.toLowerCase()} ${r.seq}` : "report"}
            onEdit={startEdit} onSave={save} onCancel={() => (editing && !isNew ? setEditing(false) : navigate(-1))}
            onDelete={async () => { try { await api(`/api/reports/${id}`, { method: "DELETE" }); navigate(k.path); } catch (e) { setError((e as Error).message); } }} />
        </div>
        {r?.status === "Cancelled" && <div className="banner cancel">Cancelled by {r.cancelledByName} · {r.cancelledAt && fmtDate(r.cancelledAt)} · {r.cancelReason}</div>}
        {r && !editing && (
          <div className="wo-actions">
            <button className="btn" onClick={() => load()}>Refresh figures</button>
            <a className="btn ghost" href={`/api/reports/${id}/export`}>Export Excel</a>
            <a className="btn ghost" href={`/api/reports/${id}/export?format=csv`}>Export CSV</a>
            {can("reports.share") && <button className="btn ghost" onClick={() => setSharing(true)}>Share</button>}
            <button className="btn ghost" onClick={() => { if (!openFull(`/view/report/${id}`, `rep-${id}`)) setError("Your browser blocked the new window. Allow pop-ups for this site, then click again."); }}>Save as PDF</button>
            {can("reports.edit") && active && <button className="btn ghost danger-text" onClick={() => setCancelling(true)}>Cancel report</button>}
            {can("reports.edit") && !active && <button className="btn" onClick={() => act(() => api(`/api/reports/${id}/reopen`, { method: "POST" }))}>Reopen</button>}
          </div>
        )}
      </article>

      {editing && f && filters ? <Editor kind={kind} f={f} setF={setF} filters={filters} hasSaved={!isNew} /> : r && <div className="print-area"><ReportDoc r={r} /></div>}
      {r && !editing && (can("reports.schedule") || can("reports.view")) && <ReportSchedulePanel key={r.id} reportId={r.id} people={filters?.people ?? []} canEdit={can("reports.schedule")} active={active} />}
      {sharing && r && <ShareDialog kind="report" targetId={r.id} name={`${r.kindLabel} ${r.seq}`} onClose={() => setSharing(false)} />}
      {editing && <div className="form-actions no-print"><button className="btn primary" disabled={saving || !f} onClick={save}>{saving ? "Saving…" : isNew ? "Make report" : "Save"}</button><button className="btn ghost" onClick={() => (isNew ? navigate(-1) : setEditing(false))}>Cancel</button></div>}
      {cancelling && <CancelDialog what="report" onClose={() => setCancelling(false)} onConfirm={(reason) => act(async () => { await api(`/api/reports/${id}/cancel`, { method: "POST", body: { reason } }); setCancelling(false); })} />}
      <ChangeHistory type="report" id={id} />
    </section>
  );
}

function Editor({ kind, f, setF, filters, hasSaved }: { kind: ReportKind; f: F; setF: (f: F) => void; filters: ReportFilters; hasSaved: boolean }) {
  const s = (key: keyof F) => (e: { target: { value: string } }) => setF({ ...f, [key]: e.target.value });
  const p = range(kind, f);
  return (
    <div className="cb-editor no-print">
      <div className="section-label">Period</div>
      <div className="fields two">
        <div className="span2 chips-filter period-kind">
          {hasSaved && <button className={f.periodKind === "keep" ? "on" : ""} onClick={() => setF({ ...f, periodKind: "keep" })}>Saved: {f.periodLabel}</button>}
          {kind === "monthly" ? <button className={f.periodKind !== "keep" ? "on" : ""} onClick={() => setF({ ...f, periodKind: "month" })}>Pick a month</button>
            : (["day", "week", "month", "custom"] as const).map((x) => <button key={x} className={f.periodKind === x ? "on" : ""} onClick={() => setF({ ...f, periodKind: x })}>{x === "custom" ? "Custom range" : x[0].toUpperCase() + x.slice(1)}</button>)}
        </div>
        {f.periodKind === "keep" ? <p className="hint span2">Keeps the saved period.</p>
          : kind === "monthly" ? <label>Month<input type="month" value={f.month} onChange={s("month")} /></label>
          : f.periodKind === "custom" ? <><label>From<input type="date" value={f.from} onChange={s("from")} /></label><label>To<input type="date" value={f.to} onChange={s("to")} /></label></>
          : <label>{f.periodKind === "day" ? "Day" : `Any day in the ${f.periodKind}`}<input type="date" value={f.periodDate} onChange={s("periodDate")} /></label>}
        <p className="hint span2">{p ? `Covers ${p.label}.` : "Pick the dates."}{kind === "monthly" && " Monthly reports cover the whole shop."}</p>
      </div>

      {kind !== "monthly" && <>
        <div className="section-label">Filters <small>optional</small></div>
        <div className="fields two">
          {kind === "time" && <label>Person<select value={f.filterUserId} onChange={s("filterUserId")}><option value="">Everyone</option>{filters.people.map((x) => <option key={x.id} value={x.id}>{x.name}</option>)}</select></label>}
          <label>Work order type<select value={f.filterTypeId} onChange={s("filterTypeId")}><option value="">Every type</option>{filters.types.map((x) => <option key={x.id} value={x.id}>{x.name}</option>)}</select></label>
          <label>Product line<select value={f.filterLineId} onChange={s("filterLineId")}><option value="">Every line</option>{filters.lines.map((x) => <option key={x.id} value={x.id}>{x.name}</option>)}</select></label>
          <label>Project<select value={f.filterProjectId} onChange={s("filterProjectId")}><option value="">Any project or none</option>{filters.projects.map((x) => <option key={x.id} value={x.id}>{x.name}</option>)}</select></label>
          {kind === "wo" && <label>Status now<select value={f.filterStatus} onChange={s("filterStatus")}><option value="">Any status</option>{filters.statuses.map((x) => <option key={x}>{x}</option>)}</select></label>}
          <p className="hint span2">{kind === "time" ? "A type, line or project filter keeps only time on matching orders or projects. A person filter leaves crew sessions out, because they aren't tied to one person." : "Covers orders opened, closed, cancelled or worked in the period."}</p>
        </div>
      </>}

      <div className="section-label">Report</div>
      <div className="fields two">
        <label className="span2">Title <small>left blank, it's named after the period</small><input value={f.title} onChange={s("title")} placeholder={p ? `${kindLabel(kind)} · ${p.label}` : ""} /></label>
        <label className="span2">Notes<textarea rows={3} value={f.notes} onChange={s("notes")} /></label>
      </div>

      <div className="section-label">Sections <small>on screen, in the PDF and in Excel</small></div>
      <div className="sec-ticks">{filters.sections[kind].map((x) => (
        <label key={x.key} className="inline-check"><input type="checkbox" checked={f.sections.includes(x.key)} onChange={(e) => setF({ ...f, sections: e.target.checked ? filters.sections[kind].map((y) => y.key).filter((k) => k === x.key || f.sections.includes(k)) : f.sections.filter((k) => k !== x.key) })} />{x.label}</label>
      ))}</div>
    </div>
  );
}
