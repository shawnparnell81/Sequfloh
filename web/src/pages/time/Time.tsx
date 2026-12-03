import { fmtDay, fmtWeekdayDay } from "../../lib/dates";
import { useCallback, useEffect, useMemo, useState } from "react";
import { Link } from "react-router-dom";
import { api } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import { clock, type Correction, type TimeRow, type WoCard } from "../../lib/wo";
import { Hero } from "../../components/Hero";
import { Modal } from "../../components/Modal";
import { fmtDate } from "../admin/AdminFrame";

type Running = { id: string; workOrderId: string | null; workOrderNumber: string | null; projectId: string | null; projectName: string | null; activity: string | null; startedAt: string } | null;
type ProjectPick = { id: string; name: string; reference: string | null; status: string };

function weekStart(d: Date) { const x = new Date(d); x.setHours(0, 0, 0, 0); x.setDate(x.getDate() - ((x.getDay() + 6) % 7)); return x; }
const addDays = (d: Date, n: number) => { const x = new Date(d); x.setDate(x.getDate() + n); return x; };
const local = (iso: string) => { const d = new Date(iso); d.setMinutes(d.getMinutes() - d.getTimezoneOffset()); return d.toISOString().slice(0, 16); };
const hrs = (t: { startedAt: string; endedAt: string | null }, now: number) => ((t.endedAt ? Date.parse(t.endedAt) : now) - Date.parse(t.startedAt)) / 3600000;

export function Time() {
  const { can, state } = useAuth();
  const me = state.status === "signedIn" ? state.me : null;
  const manageAll = can("time.manage");
  const manageTeam = manageAll || !!me?.canManageTeamTime;
  const canEdit = (userId: string) => manageAll || people.some((p) => p.id === userId);
  const [tab, setTab] = useState<"sheet" | "corr" | "day">("sheet");
  const [team, setTeam] = useState<{ id: string; userName: string; inAt: string; outAt: string | null }[]>([]);
  const [week, setWeek] = useState(weekStart(new Date()));
  const [person, setPerson] = useState<string>("me");
  const [people, setPeople] = useState<{ id: string; displayName: string }[]>([]);
  const [rows, setRows] = useState<TimeRow[] | null>(null);
  const [corr, setCorr] = useState<Correction[]>([]);
  const [running, setRunning] = useState<Running>(null);
  const [activity, setActivity] = useState("");
  const [projects, setProjects] = useState<ProjectPick[]>([]);
  const [clockProject, setClockProject] = useState("");
  const [now, setNow] = useState(Date.now());
  const [error, setError] = useState("");
  const [adding, setAdding] = useState<TimeRow | "new" | null>(null);
  const [correcting, setCorrecting] = useState<TimeRow | null>(null);
  const [deciding, setDeciding] = useState<{ c: Correction; approve: boolean } | null>(null);

  const range = useMemo(() => ({ from: week.toISOString(), to: addDays(week, 7).toISOString() }), [week]);
  const userParam = person === "all" ? "" : person === "me" ? me?.id ?? "" : person;
  const load = useCallback(async () => {
    try {
      const p = new URLSearchParams({ ...range, ...(userParam && { userId: userParam }) });
      setRows(await api<TimeRow[]>(`/api/time/entries?${p}`));
      setCorr(await api<Correction[]>("/api/time/corrections"));
      setRunning((await api<{ running: Running }>("/api/time/running")).running);
    } catch (e) { setError((e as Error).message); }
  }, [range, userParam]);
  useEffect(() => { load(); const t = setInterval(() => setNow(Date.now()), 1000); return () => clearInterval(t); }, [load]);
  useEffect(() => { api<ProjectPick[]>("/api/projects/pick?open=true").then(setProjects).catch(() => setProjects([])); }, []);
  useEffect(() => { if (manageTeam) api<{ id: string; displayName: string }[]>("/api/time/people").then(setPeople).catch(() => setPeople([])); }, [manageTeam]);
  const act = async (fn: () => Promise<unknown>) => { try { await fn(); setError(""); await load(); } catch (e) { setError((e as Error).message); } };

  const days = Array.from({ length: 7 }, (_, i) => addDays(week, i));
  const byDay = (d: Date) => (rows ?? []).filter((r) => new Date(r.startedAt).toDateString() === d.toDateString());
  const total = (rows ?? []).filter((r) => r.source !== "pause").reduce((a, r) => a + hrs(r, now), 0);
  const pending = corr.filter((c) => c.status === "Pending").length;

  return (
    <>
      <Hero compact title="Time Clock" kicker="Work orders · general work"
        actions={
          <div className="myclock">
            {running ? (
              <>
                <small>You're on</small>
                <b>{running.workOrderNumber ? <Link to={`/work-orders/${running.workOrderId}`}>{running.workOrderNumber}</Link> : running.projectName ? <Link to={`/projects/${running.projectId}`}>{running.projectName}</Link> : running.activity}</b>{running.projectName && running.activity && <small>{running.activity}</small>}
                <span className="mono big">{clock((now - Date.parse(running.startedAt)) / 1000)}</span>
                <button className="btn stop" onClick={() => act(() => api("/api/time/clock/stop", { method: "POST" }))}>Clock off</button>
              </>
            ) : true ? (
              <>
                <small>Not clocked on. Order clocks start from the order.</small>
                <div className="row">
                  {projects.length > 0 && <select value={clockProject} onChange={(e) => setClockProject(e.target.value)} aria-label="Project"><option value="">General work</option>{projects.map((p) => <option key={p.id} value={p.id}>Project: {p.name}</option>)}</select>}
                  <input placeholder={clockProject ? "What on the project? (optional)" : "General work — what is it?"} value={activity} onChange={(e) => setActivity(e.target.value)} />
                  <button className="btn primary" disabled={!clockProject && !activity.trim()} onClick={() => act(async () => { await api("/api/time/clock/start", { method: "POST", body: { activity: activity.trim() || null, projectId: clockProject || null } }); setActivity(""); })}>Clock on</button></div>
              </>
            ) : <small>Not clocked on.</small>}
          </div>
        } />
      <section className="content">
        {error && <div className="error" onClick={() => setError("")}>{error}</div>}
        <nav className="substrip inpage no-print">
          <a className={tab === "sheet" ? "on" : ""} onClick={() => setTab("sheet")}>Timesheet</a>
          <a className={tab === "corr" ? "on" : ""} onClick={() => setTab("corr")}>Corrections{pending > 0 && <b className="badge">{pending}</b>}</a>
          {manageTeam && <a className={tab === "day" ? "on" : ""} onClick={() => { setTab("day"); api<typeof team>(`/api/day/team?${new URLSearchParams(range)}`).then(setTeam).catch((e) => setError(e.message)); }}>Day clock</a>}
        </nav>

        {tab === "sheet" && (
          <>
            <div className="pm-tools no-print">
              <button className="btn ghost" onClick={() => setWeek(addDays(week, -7))}>← Week</button>
              <b className="weeklabel">{fmtDay(week)} – {fmtDay(addDays(week, 6))}</b>
              <button className="btn ghost" onClick={() => setWeek(addDays(week, 7))}>Week →</button>
              <button className="btn ghost" onClick={() => setWeek(weekStart(new Date()))}>This week</button>
              {manageTeam && (
                <select value={person} onChange={(e) => setPerson(e.target.value)} aria-label="Person">
                  <option value="me">My time</option>{manageAll ? <option value="all">Everyone</option> : <option value="all">Everyone I can see</option>}
                  {people.filter((p) => p.id !== me?.id).map((p) => <option key={p.id} value={p.id}>{p.displayName}</option>)}
                </select>
              )}
              <span className="count">{total.toFixed(2)} h this week</span>
              <span className="spacer" />
              <button className="btn primary" onClick={() => setAdding("new")}>+ Add past time</button>
              <a className="btn ghost" href={`/api/time/export?${new URLSearchParams({ ...range, ...(userParam && { userId: userParam }) })}`}>Export CSV</a>
              <button className="btn ghost" onClick={() => window.print()}>Print</button>
            </div>
            <div className="week-strip">{days.map((d) => { const h = byDay(d).filter((r) => r.source !== "pause").reduce((a, r) => a + hrs(r, now), 0); return <div key={d.toISOString()} className={`day${d.toDateString() === new Date().toDateString() ? " today" : ""}`}><small>{fmtWeekdayDay(d, true)}</small><b>{h ? h.toFixed(1) : "–"}</b><span className="mono">{h ? "h" : ""}</span></div>; })}</div>
            <table className="grid-table">
              <thead><tr><th>Person</th><th>On</th><th>Start</th><th>End</th><th className="num">Hours</th><th>Note</th><th /></tr></thead>
              <tbody>
                {rows?.length === 0 && <tr className="static"><td colSpan={7} className="muted">No time this week.</td></tr>}
                {rows?.map((r) => (
                  <tr key={r.id} className="static">
                    <td>{r.userName}{r.source === "manual" && <small className="tagm">added</small>}{r.source === "pause" && <small className="tagm">pause · not job time</small>}</td>
                    <td>{r.workOrderId ? <Link to={`/work-orders/${r.workOrderId}`} className="mono b">{r.workOrderNumber}</Link> : r.projectId ? <><Link to={`/projects/${r.projectId}`} className="b">Project: {r.projectName}</Link>{r.activity && <i> · {r.activity}</i>}</> : <i>{r.activity}</i>}{r.workOrderTitle && <small className="muted"> · {r.workOrderTitle}</small>}</td>
                    <td>{fmtDate(r.startedAt)}</td>
                    <td>{r.endedAt ? fmtDate(r.endedAt) : <b className="live-t">running</b>}</td>
                    <td className="num mono">{hrs(r, now).toFixed(2)}</td>
                    <td>{r.note}{r.pendingCorrection && <span className="so">Correction asked</span>}</td>
                    <td className="nowrap">
                      {r.userId === me?.id && r.endedAt && !r.pendingCorrection && r.source !== "pause" && <button className="mini" onClick={() => setCorrecting(r)}>Request correction</button>}
                      {canEdit(r.userId) && r.endedAt && <> <button className="mini" onClick={() => setAdding(r)}>Edit</button> <button className="mini ghost" onClick={() => { if (confirm("Delete this time entry?")) act(() => api(`/api/time/entries/${r.id}`, { method: "DELETE" })); }}>Delete</button></>}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </>
        )}

        {tab === "day" && (
          <table className="grid-table">
            <thead><tr><th>Person</th><th>Clocked in</th><th>Clocked out</th><th className="num">Hours</th></tr></thead>
            <tbody>
              {team.length === 0 && <tr className="static"><td colSpan={4} className="muted">No day clock this week.</td></tr>}
              {team.map((d) => <tr key={d.id} className="static"><td>{d.userName}</td><td>{fmtDate(d.inAt)}</td><td>{d.outAt ? fmtDate(d.outAt) : <b className="live-t">in</b>}</td><td className="num mono">{hrs({ startedAt: d.inAt, endedAt: d.outAt }, now).toFixed(2)}</td></tr>)}
            </tbody>
          </table>
        )}

        {tab === "corr" && (
          <table className="grid-table">
            <thead><tr><th>Person</th><th>Order</th><th>Was</th><th>Asked for</th><th>Reason</th><th>Status</th><th /></tr></thead>
            <tbody>
              {corr.length === 0 && <tr className="static"><td colSpan={7} className="muted">No correction requests.</td></tr>}
              {corr.map((c) => (
                <tr key={c.id} className="static">
                  <td>{c.userName}</td><td className="mono">{c.workOrderNumber ?? "General"}</td>
                  <td className="small">{c.oldStartedAt && fmtDate(c.oldStartedAt)} → {c.oldEndedAt && fmtDate(c.oldEndedAt)}</td>
                  <td className="small b">{fmtDate(c.startedAt)} → {fmtDate(c.endedAt)}</td>
                  <td>{c.reason}</td>
                  <td><span className={`wstat s-${c.status.toLowerCase()}`}>{c.status}</span>{c.decidedByName && <small className="muted"> · {c.decidedByName}{c.decisionNote && `: ${c.decisionNote}`}</small>}</td>
                  <td className="nowrap">{canEdit(c.userId) && c.status === "Pending" && <><button className="mini save" onClick={() => setDeciding({ c, approve: true })}>Approve</button> <button className="mini ghost" onClick={() => setDeciding({ c, approve: false })}>Reject</button></>}</td>
                </tr>
              ))}
            </tbody>
          </table>
        )}
      </section>

      {adding && <EntryDialog entry={adding === "new" ? null : adding} manage={manageTeam} people={people} meId={me?.id ?? ""} onClose={() => setAdding(null)} onSaved={() => { setAdding(null); load(); }} />}
      {correcting && <CorrectionDialog entry={correcting} onClose={() => setCorrecting(null)} onSaved={() => { setCorrecting(null); load(); }} />}
      {deciding && <DecideDialog {...deciding} onClose={() => setDeciding(null)} onDone={() => { setDeciding(null); load(); }} />}
    </>
  );
}

function EntryDialog({ entry, manage, people, meId, onClose, onSaved }: { entry: TimeRow | null; manage: boolean; people: { id: string; displayName: string }[]; meId: string; onClose: () => void; onSaved: () => void }) {
  const [orders, setOrders] = useState<WoCard[]>([]);
  const [f, setF] = useState({
    userId: entry?.userId ?? meId, workOrderId: entry?.workOrderId ?? "", projectId: entry?.projectId ?? "", activity: entry?.activity ?? "",
    startedAt: entry ? local(entry.startedAt) : "", endedAt: entry?.endedAt ? local(entry.endedAt) : "", note: entry?.note ?? "",
  });
  const [error, setError] = useState("");
  const [projects, setProjects] = useState<ProjectPick[]>([]);
  useEffect(() => { api<WoCard[]>("/api/wo?status=").then(setOrders).catch(() => setOrders([])); api<ProjectPick[]>("/api/projects/pick").then(setProjects).catch(() => setProjects([])); }, []);
  const save = async () => {
    try {
      const body = { workOrderId: f.workOrderId || null, projectId: f.workOrderId ? null : f.projectId || null, activity: f.workOrderId ? null : f.activity, startedAt: new Date(f.startedAt).toISOString(), endedAt: new Date(f.endedAt).toISOString(), note: f.note || null, userId: f.userId || null };
      if (entry) await api(`/api/time/entries/${entry.id}`, { method: "PUT", body }); else await api("/api/time/entries", { method: "POST", body });
      onSaved();
    } catch (e) { setError((e as Error).message); }
  };
  return (
    <Modal title={entry ? "Edit time" : "Add past time"} onClose={onClose} actions={<button className="rb primary" disabled={!f.startedAt || !f.endedAt} onClick={save}>Save</button>}>
      {error && <div className="error">{error}</div>}
      <div className="fields">
        {manage && !entry && <label>Person<select value={f.userId} onChange={(e) => setF({ ...f, userId: e.target.value })}><option value={meId}>Me</option>{people.filter((p) => p.id !== meId).map((p) => <option key={p.id} value={p.id}>{p.displayName}</option>)}</select></label>}
        <label>Work order<select value={f.workOrderId} onChange={(e) => setF({ ...f, workOrderId: e.target.value })}><option value="">General work (no order)</option>{orders.map((o) => <option key={o.id} value={o.id}>{o.number} — {o.title}</option>)}</select></label>
        {!f.workOrderId && projects.length > 0 && <label>Project <small>optional</small><select value={f.projectId} onChange={(e) => setF({ ...f, projectId: e.target.value })}><option value="">No project</option>{projects.map((p) => <option key={p.id} value={p.id}>{p.name}{p.status !== "Open" ? ` (${p.status.toLowerCase()})` : ""}</option>)}</select></label>}
        {!f.workOrderId && <label>What it was for{f.projectId && <small> optional</small>}<input value={f.activity} onChange={(e) => setF({ ...f, activity: e.target.value })} /></label>}
        <label>Start<input type="datetime-local" value={f.startedAt} onChange={(e) => setF({ ...f, startedAt: e.target.value })} /></label>
        <label>End<input type="datetime-local" value={f.endedAt} onChange={(e) => setF({ ...f, endedAt: e.target.value })} /></label>
        <label>Note <small>optional</small><input value={f.note} onChange={(e) => setF({ ...f, note: e.target.value })} /></label>
      </div>
    </Modal>
  );
}

function CorrectionDialog({ entry, onClose, onSaved }: { entry: TimeRow; onClose: () => void; onSaved: () => void }) {
  const [f, setF] = useState({ startedAt: local(entry.startedAt), endedAt: entry.endedAt ? local(entry.endedAt) : "", reason: "" });
  const [error, setError] = useState("");
  return (
    <Modal title="Request a correction" onClose={onClose} actions={<button className="rb primary" disabled={!f.reason.trim()} onClick={async () => {
      try { await api(`/api/time/entries/${entry.id}/corrections`, { method: "POST", body: { startedAt: new Date(f.startedAt).toISOString(), endedAt: new Date(f.endedAt).toISOString(), reason: f.reason } }); onSaved(); } catch (e) { setError((e as Error).message); }
    }}>Send request</button>}>
      {error && <div className="error">{error}</div>}
      <p className="muted">Your time stays as it is until someone who manages time approves the change.</p>
      <div className="fields">
        <label>Should start<input type="datetime-local" value={f.startedAt} onChange={(e) => setF({ ...f, startedAt: e.target.value })} /></label>
        <label>Should end<input type="datetime-local" value={f.endedAt} onChange={(e) => setF({ ...f, endedAt: e.target.value })} /></label>
        <label>Reason<textarea rows={3} value={f.reason} onChange={(e) => setF({ ...f, reason: e.target.value })} /></label>
      </div>
    </Modal>
  );
}

function DecideDialog({ c, approve, onClose, onDone }: { c: Correction; approve: boolean; onClose: () => void; onDone: () => void }) {
  const [note, setNote] = useState("");
  const [error, setError] = useState("");
  return (
    <Modal title={`${approve ? "Approve" : "Reject"} ${c.userName}'s correction`} onClose={onClose}
      actions={<button className={`rb ${approve ? "primary" : "danger solid"}`} disabled={!approve && !note.trim()} onClick={async () => {
        try { await api(`/api/time/corrections/${c.id}/${approve ? "approve" : "reject"}`, { method: "POST", body: { note: note || null } }); onDone(); } catch (e) { setError((e as Error).message); }
      }}>{approve ? "Approve" : "Reject"}</button>}>
      {error && <div className="error">{error}</div>}
      <p>{fmtDate(c.startedAt)} → {fmtDate(c.endedAt)}</p>
      <label>{approve ? "Note (optional)" : "Reason"}<textarea rows={3} value={note} onChange={(e) => setNote(e.target.value)} /></label>
    </Modal>
  );
}
