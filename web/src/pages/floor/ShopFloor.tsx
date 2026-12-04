import { fmtWeekdayDay } from "../../lib/dates";
import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { useNavigate } from "react-router-dom";
import { api } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import { clock, HAS_TIME, hours, initials, totalSeconds, type Board, type WoCard, type WoType } from "../../lib/wo";
import { floorProjects, hrs, type ProjectRow } from "../../lib/projects";
import { useWoActions } from "../wo/actions";
import { NewInspectionButton, clockChanged } from "../../lib/floor";

const POLL_MS = 10_000;

function startOfToday() { const d = new Date(); d.setHours(0, 0, 0, 0); return d.toISOString(); }

/** Home. Every open order is listed the moment it's made, with who is on it, live clocks, and who closed it. */
export function ShopFloor() {
  const { can, state } = useAuth();
  const me = state.status === "signedIn" ? state.me : null;
  const navigate = useNavigate();
  const [board, setBoard] = useState<Board | null>(null);
  const [projects, setProjects] = useState<ProjectRow[] | null>(null);
  const [onProject, setOnProject] = useState<string | null>(null);
  const [types, setTypes] = useState<WoType[]>([]);
  const [filter, setFilter] = useState<string>("all");
  const [sel, setSel] = useState<string | null>(null);
  const [error, setError] = useState("");
  const [now, setNow] = useState(Date.now());
  const skew = useRef(0);
  const canProjects = can("projects.view");
  const canTime = can("time.log");

  const load = useCallback(async () => {
    try {
      const b = await api<Board>(`/api/wo/board?since=${encodeURIComponent(startOfToday())}`);
      skew.current = Date.parse(b.serverNow) - Date.now();
      setBoard(b);
    } catch (e) { setError((e as Error).message); }
    if (canProjects) {
      try { setProjects(floorProjects(await api<ProjectRow[]>("/api/projects?status=Open"))); }
      catch { setProjects([]); }
    } else setProjects(null);
    if (canTime) {
      try {
        const r = await api<{ running: { projectId: string | null } | null }>("/api/time/running");
        setOnProject(r.running?.projectId ?? null);
      } catch { setOnProject(null); }
    }
  }, [canProjects, canTime]);
  useEffect(() => {
    load(); api<WoType[]>("/api/wo-types").then(setTypes).catch(() => undefined);
    const p = setInterval(load, POLL_MS);
    const t = setInterval(() => setNow(Date.now()), 1000);
    return () => { clearInterval(p); clearInterval(t); };
  }, [load]);
  const { ask, post, dialog } = useWoActions(() => { load(); clockChanged(); }, setError);
  const postProject = async (action: "clock" | "stop", id: string) => {
    try {
      if (action === "clock") await api(`/api/projects/${id}/clock`, { method: "POST", body: { activity: null } });
      else await api("/api/time/clock/stop", { method: "POST" });
      setError("");
      await load();
      clockChanged();
    } catch (e) { setError((e as Error).message); }
  };

  const at = now + skew.current;
  const orders = useMemo(() => {
    const list = board?.orders ?? [];
    if (filter === "all") return list;
    if (filter === "mine") return list.filter((o) => o.crew.some((c) => c.userId === me?.id));
    return list.filter((o) => o.typeId === filter);
  }, [board, filter, me?.id]);

  const lanes: { key: string; label: string; sub: string; items: WoCard[] }[] = [
    { key: "new", label: "New", sub: "auto-listed", items: orders.filter((o) => o.status === "New") },
    { key: "work", label: "In work", sub: "clocks running", items: orders.filter((o) => o.status === "In work") },
    { key: "hold", label: "On hold", sub: "waiting", items: orders.filter((o) => o.status === "On hold") },
    { key: "closed", label: "Closed", sub: "today", items: orders.filter((o) => o.status === "Closed") },
  ];
  const activeTypes = types.filter((t) => t.isActive);
  const today = fmtWeekdayDay(new Date());

  return (
    <div className="floor">
      <header className="floor-hero no-print">
        <div className="hazard" aria-hidden />
        <div className="floor-hero-main">
          <div className="kicker live"><i /> Live · {today}</div>
          <h1 className="floor-title"><span>Shop</span><span className="outline">Floor</span></h1>
        </div>
        <div className="floor-side">
          {can("wo.create") && <button className="btn primary big" onClick={() => navigate("/work-orders/new")}>+ New work order</button>}
          {can("projects.edit") && <button className="btn big" onClick={() => navigate("/projects/new")}>+ New project</button>}
          <NewInspectionButton />
          <div className="counters">
            <Counter n={board?.counts.inWork} label="In work now" tone="orange" />
            <Counter n={board?.counts.unclaimed} label="Unclaimed" tone="yellow" />
            <Counter n={board?.counts.closedToday} label="Closed today" tone="green" />
            {canProjects && <Counter n={projects?.length} label="Open projects" tone="blue" />}
          </div>
        </div>
      </header>

      <div className="floor-body">
        <section className="floor-main">
          {error && <div className="error" onClick={() => setError("")}>{error}</div>}
          <div className="type-chips no-print">
            <button className={filter === "all" ? "on" : ""} onClick={() => setFilter("all")}>All</button>
            {activeTypes.map((t) => <button key={t.id} className={`${filter === t.id ? "on" : ""} c-${t.color}`} onClick={() => setFilter(t.id)}>{t.name}</button>)}
            <button className={filter === "mine" ? "on" : ""} onClick={() => setFilter("mine")}>Mine</button>
            <button className="ghost" onClick={() => window.print()}>Print board</button>
          </div>
          {!board && <div className="busy">Loading the floor…</div>}
          {board && activeTypes.length === 0 && types.length === 0 && (
            <div className="empty-board">No work order types yet. {can("wo.types") ? <a href="/admin/wo-types" onClick={(e) => { e.preventDefault(); navigate("/admin/wo-types"); }}>Add them in Admin</a> : "An Admin adds them."}</div>
          )}
          {canProjects && projects && (
            <div className="lane">
              <div className="lane-label"><b>Projects</b><small>open now</small><span className="lane-n">{projects.length}</span></div>
              <div className="lane-cards">
                {projects.length === 0 && <div className="lane-empty">No open projects.</div>}
                {projects.map((p) => {
                  const mine = onProject === p.id;
                  return (
                    <div key={p.id} className={`ticket proj${sel === p.id ? " sel" : ""}`}
                      onClick={() => setSel(sel === p.id ? null : p.id)} onDoubleClick={() => navigate(`/projects/${p.id}`)}>
                      <div className="t-head">
                        <span className="t-num">{p.name}</span>
                        <span className="t-stamp">Project</span>
                      </div>
                      <div className="t-title">{p.reference || p.customer || "Open project"}</div>
                      <div className="t-state">
                        <span className={`pstat s-${p.status.toLowerCase()}`}>{p.status}</span>
                        {p.running > 0 && <span className="timer on"><i />{p.running} on now</span>}
                        <span className="closed-by">{hrs(p.totalHours)} h</span>
                      </div>
                      <div className="t-foot">
                        <div><small>Orders</small>{p.orders}</div>
                        <div><small>Open</small>{p.openOrders}</div>
                        <div><small>Customer</small>{p.customer ?? "—"}</div>
                      </div>
                      {sel === p.id && (
                        <div className="t-actions no-print" onClick={(e) => e.stopPropagation()}>
                          <div className="t-row">
                            {p.status === "Open" && canTime && !mine && <button className="go" onClick={() => postProject("clock", p.id)}>Clock on project</button>}
                            {mine && <button className="stop" onClick={() => postProject("stop", p.id)}>Clock off</button>}
                            {p.status === "Open" && can("wo.create") && <button onClick={() => navigate(`/work-orders/new?projectId=${p.id}`)}>+ Work order</button>}
                            <button onClick={() => navigate(`/projects/${p.id}`)}>Open</button>
                          </div>
                          <div className="t-row small">
                            <button disabled={!can("chargebacks.edit")} onClick={() => navigate(`/reports/chargebacks/new?projectId=${p.id}`)}>Build chargeback</button>
                          </div>
                        </div>
                      )}
                    </div>
                  );
                })}
              </div>
            </div>
          )}
          {board && lanes.map((lane) => (lane.items.length > 0 || lane.key !== "hold") && (
            <div className="lane" key={lane.key}>
              <div className="lane-label"><b>{lane.label}</b><small>{lane.sub}</small><span className="lane-n">{lane.items.length}</span></div>
              <div className="lane-cards">
                {lane.items.length === 0 && <div className="lane-empty">Nothing {lane.key === "closed" ? "closed yet today" : lane.key === "new" ? "waiting" : "here"}.</div>}
                {lane.items.map((o) => {
                  const mineRunning = o.running.some((r) => r.userId === me?.id);
                  const onCrew = o.crew.some((c) => c.userId === me?.id);
                  const open = ["New", "In work"].includes(o.status);
                  return (
                    <div key={o.id} className={`ticket c-${o.typeColor}${sel === o.id ? " sel" : ""}${o.status === "Closed" ? " done" : ""}`}
                      onClick={() => setSel(sel === o.id ? null : o.id)} onDoubleClick={() => navigate(`/work-orders/${o.id}`)}>
                      <div className="t-head">
                        <span className="t-num mono">{o.number}</span>
                        <span className="t-stamp">{o.typeName}</span>
                      </div>
                      <div className="t-title">{o.title}</div>
                      <div className="t-state">
                        {o.status === "New" && <span className="unclaimed">Unclaimed{can("wo.work") && " · tap to claim"}</span>}
                        {o.crew.length > 0 && <span className="avatars">{o.crew.slice(0, 4).map((c) => <i key={c.userId} title={c.userName} className={o.running.some((r) => r.userId === c.userId) ? "live" : ""}>{initials(c.userName)}</i>)}{o.crew.length > 4 && <i>+{o.crew.length - 4}</i>}</span>}
                        {o.status === "In work" && <span className={`timer${o.running.length ? " on" : ""}`}><i />{clock(totalSeconds(o, at))}</span>}
                        {o.status === "On hold" && <span className="held">Hold: {o.holdReason}</span>}
                        {o.status === "Closed" && <span className="closed-by">✓ Closed by {o.closedByName ? initials(o.closedByName) : "—"} · {hours(o.loggedSeconds)}</span>}
                        {(o.signOffRequired || o.signedOff) && <span className={`so${o.signedOff ? " ok" : ""}`}>{o.signedOff ? "Signed off" : "Sign-off"}</span>}
                      </div>
                      <div className="t-foot">
                        <div><small>Line</small>{o.lineName ?? "—"}</div>
                        <div><small>Part</small><span className="mono">{o.partNumber ?? "—"}</span></div>
                        <div><small>Customer</small>{o.customer ?? "—"}</div>
                      </div>
                      {sel === o.id && (
                        <div className="t-actions no-print" onClick={(e) => e.stopPropagation()}>
                          <div className="t-row">
                            {open && !mineRunning && <button className="go" onClick={() => post(o, "start")}>{o.crew.length === 0 || onCrew ? "Clock on job" : "Join"}</button>}
                            {mineRunning && <button className="stop" onClick={() => post(o, "stop")}>Clock off job</button>}
                            {o.status === "On hold" && (can("wo.work") || can("wo.edit")) && <button className="go" onClick={() => post(o, "resume")}>Resume</button>}
                            {open && (can("wo.work") || can("wo.edit")) && <button onClick={() => ask("hold", o)}>Hold</button>}
                            {can("wo.close") && ["New", "In work", "On hold"].includes(o.status) && <button className="close" onClick={() => ask("close", o)}>Close</button>}
                            <button onClick={() => navigate(`/work-orders/${o.id}`)}>Open</button>
                          </div>
                          <div className="t-row small">
                            <button onClick={() => window.open(`/view/wo/${o.id}/traveler`, `trav-${o.id}`)}>Print</button>
                            <button disabled={!can("wo.edit")} onClick={() => navigate(`/work-orders/${o.id}?edit=1`)}>Edit</button>
                            <button disabled={!can("wo.cancel") || o.status === "Closed"} onClick={() => ask("cancel", o)}>Cancel</button>
                            <button className="del" disabled={!can("wo.delete") || o.hasTime} title={o.hasTime ? HAS_TIME : undefined} onClick={() => ask("delete", o)}>Delete</button>
                          </div>
                        </div>
                      )}
                    </div>
                  );
                })}
              </div>
            </div>
          ))}
        </section>

        <aside className="floor-aside">
          <div className="aside-head"><b>On the floor</b><span>{board?.onFloor.length ?? 0} clocked in</span></div>
          {board?.onFloor.length === 0 && <div className="aside-empty">Nobody is clocked in.</div>}
          {board?.onFloor.map((p) => (
            <div key={p.userId} className="who" onClick={() => p.workOrderId && navigate(`/work-orders/${p.workOrderId}`)}>
              <i>{initials(p.userName)}</i>
              <div><b>{p.userName}</b><small className="mono">{p.workOrderNumber ?? p.activity ?? "General work"}</small></div>
              <span className="mono">{clock((at - Date.parse(p.startedAt)) / 1000).replace(/^00:/, "")}</span>
            </div>
          ))}
          <div className="aside-note">Updates every 10 seconds. Scan a traveler into the search bar to jump to its order.</div>
        </aside>
      </div>
      {dialog}
    </div>
  );
}

function Counter({ n, label, tone }: { n: number | undefined; label: string; tone: string }) {
  return <div className={`counter t-${tone}`}><b>{n === undefined ? "–" : String(n).padStart(2, "0")}</b><small>{label}</small></div>;
}
