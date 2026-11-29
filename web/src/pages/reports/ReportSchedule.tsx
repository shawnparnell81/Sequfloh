import { useCallback, useEffect, useState } from "react";
import { api } from "../../lib/api";
import { fmtDateTime } from "../../lib/dates";
import { fmtSize } from "../../lib/files";

type Schedule = { id: string; frequency: string; dayOfWeek: number; dayOfMonth: number; hour: number; period: string; format: string; recipients: string[]; isActive: boolean; nextRunAt: string | null; lastRunAt: string | null; lastResult: string | null; updatedAt: string; updatedByName: string | null; text: string };
type Run = { id: string; ranAt: string; periodLabel: string; fileName: string; size: number; emailed: number; result: string };
type Data = { schedule: Schedule | null; runs: Run[]; emailConfigured: boolean; timeZone: string };

const DAYS = ["Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday"];
const hourLabel = (h: number) => `${h % 12 === 0 ? 12 : h % 12}:00 ${h < 12 ? "AM" : "PM"}`;

/** A report that runs itself: saved here each time, and emailed when the shop's own mail server is set up (free; no paid service). */
export function ReportSchedulePanel({ reportId, people, canEdit, active }: { reportId: string; people: { id: string; name: string }[]; canEdit: boolean; active: boolean }) {
  const [d, setD] = useState<Data | null>(null);
  const [f, setF] = useState<{ frequency: string; dayOfWeek: number; dayOfMonth: number; hour: number; period: string; format: string; recipients: string[]; isActive: boolean } | null>(null);
  const [error, setError] = useState("");
  const [note, setNote] = useState("");
  const load = useCallback(() => api<Data>(`/api/reports/${reportId}/schedule`).then(setD).catch((e) => setError(e.message)), [reportId]);
  useEffect(() => { load(); }, [load]);
  if (!d) return null;
  const s = d.schedule;
  const start = () => setF(s ? { frequency: s.frequency, dayOfWeek: s.dayOfWeek, dayOfMonth: s.dayOfMonth, hour: s.hour, period: s.period, format: s.format, recipients: s.recipients, isActive: s.isActive }
    : { frequency: "monthly", dayOfWeek: 1, dayOfMonth: 1, hour: 7, period: "previous", format: "xlsx", recipients: [], isActive: true });
  const act = async (fn: () => Promise<unknown>, done = "") => { try { await fn(); setError(""); setNote(done); await load(); } catch (e) { setError((e as Error).message); } };
  const name = (id: string) => people.find((p) => p.id === id)?.name ?? "Someone no longer listed";

  return (
    <section className="rep-sched no-print">
      <div className="section-label">Schedule <small>times in {d.timeZone}</small></div>
      {error && <div className="error" onClick={() => setError("")}>{error}</div>}
      {note && <div className="callout ok" onClick={() => setNote("")}>{note}</div>}
      {!d.emailConfigured && <p className="hint">Email isn't set up on this server, so scheduled runs are saved here to download and nothing is emailed. Admin can add the shop's own mail server (SMTP) at no cost.</p>}
      {f ? (
        <div className="cb-editor">
          <div className="fields two">
            <label>How often<select value={f.frequency} onChange={(e) => setF({ ...f, frequency: e.target.value })}><option value="daily">Daily</option><option value="weekly">Weekly</option><option value="monthly">Monthly</option></select></label>
            {f.frequency === "weekly" && <label>Day<select value={f.dayOfWeek} onChange={(e) => setF({ ...f, dayOfWeek: Number(e.target.value) })}>{DAYS.map((x, i) => <option key={x} value={i}>{x}</option>)}</select></label>}
            {f.frequency === "monthly" && <label>Day of the month<select value={f.dayOfMonth} onChange={(e) => setF({ ...f, dayOfMonth: Number(e.target.value) })}>{Array.from({ length: 28 }, (_, i) => <option key={i + 1} value={i + 1}>{i + 1}</option>)}</select></label>}
            <label>Time<select value={f.hour} onChange={(e) => setF({ ...f, hour: Number(e.target.value) })}>{Array.from({ length: 24 }, (_, h) => <option key={h} value={h}>{hourLabel(h)}</option>)}</select></label>
            <label>Each run covers<select value={f.period} onChange={(e) => setF({ ...f, period: e.target.value })}><option value="previous">The {f.frequency === "daily" ? "day" : f.frequency === "weekly" ? "week" : "month"} just finished</option><option value="report">This report's saved period</option></select></label>
            <label>File<select value={f.format} onChange={(e) => setF({ ...f, format: e.target.value })}><option value="xlsx">Excel (.xlsx)</option><option value="csv">CSV (.csv)</option></select></label>
            <label className="inline-check"><input type="checkbox" checked={f.isActive} onChange={(e) => setF({ ...f, isActive: e.target.checked })} /> On</label>
          </div>
          <div className="section-label">Email it to <small>{d.emailConfigured ? "active people with an email" : "used once email is set up"}</small></div>
          <div className="sec-ticks">{people.map((p) => (
            <label key={p.id} className="inline-check"><input type="checkbox" checked={f.recipients.includes(p.id)} onChange={(e) => setF({ ...f, recipients: e.target.checked ? [...f.recipients, p.id] : f.recipients.filter((x) => x !== p.id) })} />{p.name}</label>
          ))}</div>
          <div className="form-actions">
            <button className="btn primary" onClick={() => act(async () => { await api(`/api/reports/${reportId}/schedule`, { method: "PUT", body: f }); setF(null); }, "Schedule saved.")}>Save schedule</button>
            <button className="btn ghost" onClick={() => setF(null)}>Cancel</button>
          </div>
        </div>
      ) : s ? (
        <div className="ready-row">
          <span className={`ready-tag ${s.isActive ? "ok" : "todo"}`}>{s.isActive ? "On" : "Off"}</span>
          <div><b>{s.text}</b> · {s.format === "csv" ? "CSV" : "Excel"} · {s.period === "previous" ? "covers the period just finished" : "covers the saved period"}
            <div className="small muted">{s.isActive && s.nextRunAt && <>Next run {fmtDateTime(s.nextRunAt)} · </>}{s.recipients.length ? `Emails ${s.recipients.map(name).join(", ")}` : "No one is set to get it by email"} · set by {s.updatedByName} {fmtDateTime(s.updatedAt)}</div></div>
          {canEdit && <span className="rs-actions">
            <button className="btn" onClick={start}>Change</button>
            {active && <button className="btn ghost" onClick={() => act(async () => { const r = await api<{ result: string }>(`/api/reports/${reportId}/schedule/run-now`, { method: "POST" }); setNote(r.result); }, "")}>Run now</button>}
            <button className="btn ghost danger-text" onClick={() => act(() => api(`/api/reports/${reportId}/schedule`, { method: "DELETE" }), "Schedule removed. Earlier runs are kept below.")}>Remove</button>
          </span>}
        </div>
      ) : (
        <div className="ready-row"><span className="ready-tag todo">None</span><div>This report doesn't run on a schedule.</div>{canEdit && active && <button className="btn" onClick={start}>Set a schedule</button>}</div>
      )}
      {d.runs.length > 0 && (
        <table className="grid-table rs-runs">
          <thead><tr><th>Ran</th><th>Covers</th><th>File</th><th className="num">Size</th><th>Result</th></tr></thead>
          <tbody>{d.runs.map((x) => (
            <tr key={x.id} className="static"><td className="small nowrap">{fmtDateTime(x.ranAt)}</td><td>{x.periodLabel}</td>
              <td><a className="mono small" href={`/api/reports/runs/${x.id}/download`}>{x.fileName}</a></td><td className="num mono">{fmtSize(x.size)}</td><td className="small">{x.result}</td></tr>))}</tbody>
        </table>
      )}
    </section>
  );
}
