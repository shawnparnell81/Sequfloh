import { fmtWeekdayDay } from "../../lib/dates";
import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { useNavigate } from "react-router-dom";
import { api } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import { clock, HAS_TIME, hours, initials, isOverdue, todayYmd, totalSeconds, type Board, type FaiReviewItem, type WoCard, type WoType } from "../../lib/wo";
import { Face } from "../../components/Face";
import { fmtDate } from "../admin/AdminFrame";
import { floorProjects, hrs, type ProjectRow } from "../../lib/projects";
import { useWoActions } from "../wo/actions";
import { NewInspectionButton, clockChanged } from "../../lib/floor";
import { DueTag } from "../../components/DueTag";
import { floorMove } from "../../lib/floorMoves";
import { useCountUp } from "../../components/CountUp";
import { SkeletonBoard } from "../../components/Skeleton";

const POLL_MS = 10_000;

function startOfToday() { const d = new Date(); d.setHours(0, 0, 0, 0); return d.toISOString(); }

/** Home. Every open order is listed the moment it's made, with who is on it, live clocks, and who closed it. */
export function ShopFloor() {
  const { can, state } = useAuth();
  const me = state.status === "signedIn" ? state.me : null;
  const navigate = useNavigate();
  const [board, setBoard] = useState<Board | null>(null);
  const [review, setReview] = useState<FaiReviewItem[]>([]);
  const [revSel, setRevSel] = useState<string | null>(null);
  const [projects, setProjects] = useState<ProjectRow[] | null>(null);
  const [onProject, setOnProject] = useState<string | null>(null);
  const [types, setTypes] = useState<WoType[]>([]);
  const [filter, setFilter] = useState<string>("all");
  const [sel, setSel] = useState<string | null>(null);
  const [drag, setDrag] = useState<WoCard | null>(null);
  const [over, setOver] = useState<string | null>(null);
  const [menu, setMenu] = useState<{ o: WoCard; x: number; y: number } | null>(null);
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
      api<FaiReviewItem[]>("/api/wo/fai-review").then(setReview).catch(() => undefined);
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
  const dueToday = todayYmd(new Date(now));
  const overdue = useMemo(() => (board?.orders ?? []).filter((o) => isOverdue(o, dueToday)).length, [board, dueToday]);
  const orders = useMemo(() => {
    const list = board?.orders ?? [];
    if (filter === "all") return list;
    if (filter === "overdue") return list.filter((o) => isOverdue(o, dueToday));
    if (filter === "mine") return list.filter((o) => o.crew.some((c) => c.userId === me?.id));
    return list.filter((o) => o.typeId === filter);
  }, [board, filter, me?.id, dueToday]);

  const lanes: { key: string; label: string; sub: string; items: WoCard[] }[] = [
    { key: "new", label: "New", sub: "auto-listed", items: orders.filter((o) => o.status === "New") },
    { key: "work", label: "In work", sub: "clocks running", items: orders.filter((o) => o.status === "In work") },
    { key: "hold", label: "On hold", sub: "waiting", items: orders.filter((o) => o.status === "On hold") },
    { key: "closed", label: "Closed", sub: "today", items: orders.filter((o) => o.status === "Closed") },
  ];
  const activeTypes = types.filter((t) => t.isActive);
  const worker = can("wo.work") || can("wo.edit");
  // A drop runs the same action, with the same confirm dialog, as the ticket's button would.
  const dropAction = (o: WoCard, lane: string): (() => void) | null => {
    const m = floorMove(o.status, lane, o.crew.length > 0);
    if (m === "start" && !o.running.some((r) => r.userId === me?.id)) return () => post(o, "start");
    if (m === "resume" && worker) return () => post(o, "resume");
    if (m === "hold" && worker) return () => ask("hold", o);
    if (m === "close" && can("wo.close")) return () => ask("close", o);
    return null;
  };
  const ticketActions = (o: WoCard): MenuItem[] => {
    const mineRunning = o.running.some((r) => r.userId === me?.id);
    const onCrew = o.crew.some((c) => c.userId === me?.id);
    const open = ["New", "In work"].includes(o.status);
    const items: (MenuItem | false)[] = [
      open && !mineRunning && { label: o.crew.length === 0 || onCrew ? "Clock on job" : "Join", run: () => post(o, "start"), tone: "go" },
      mineRunning && { label: "Clock off job", run: () => post(o, "stop"), tone: "stop" },
      o.status === "On hold" && worker && { label: "Resume", run: () => post(o, "resume"), tone: "go" },
      open && worker && { label: "Hold…", run: () => ask("hold", o) },
      can("wo.close") && ["New", "In work", "On hold"].includes(o.status) && { label: "Close…", run: () => ask("close", o), tone: "close" },
      { label: "Open", run: () => navigate(`/work-orders/${o.id}`) },
      { label: "Print traveler", run: () => window.open(`/view/wo/${o.id}/traveler`, `trav-${o.id}`) },
      can("wo.edit") && { label: "Edit", run: () => navigate(`/work-orders/${o.id}?edit=1`) },
      can("wo.cancel") && o.status !== "Closed" && { label: "Cancel…", run: () => ask("cancel", o), tone: "del" },
      can("wo.delete") && !o.hasTime && { label: "Delete…", run: () => ask("delete", o), tone: "del" },
    ];
    return items.filter((i): i is MenuItem => !!i);
  };
  const today = fmtWeekdayDay(new Date());

  return (
    <div className="floor">
      <header className="floor-hero no-print">
        <div className="hazard" aria-hidden />
        <div className="floor-hero-top">
          <div className="kicker live"><i /> Live · {today}</div>
          <div className="floor-actions">
            {can("wo.create") && <button className="btn primary big" onClick={() => navigate("/work-orders/new")}>+ New work order</button>}
            {can("projects.edit") && <button className="btn big" onClick={() => navigate("/projects/new")}>+ New project</button>}
            <NewInspectionButton className="btn big" />
          </div>
        </div>
        <div className="floor-hero-bottom">
          <h1 className="floor-title"><span>Shop</span><span className="outline">Floor</span></h1>
          <div className="counters">
            <Counter n={board?.counts.inWork} label="In work now" tone="orange" />
            <Counter n={board?.counts.unclaimed} label="Unclaimed" tone="yellow" />
            <Counter n={board?.counts.closedToday} label="Closed today" tone="green" />
            {overdue > 0 && <button type="button" className="counter-btn" onClick={() => setFilter("overdue")} title="Show only overdue orders"><Counter n={overdue} label="Overdue" tone="red" /></button>}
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
            <button className={filter === "overdue" ? "on" : ""} onClick={() => setFilter("overdue")}>Overdue{overdue > 0 ? ` (${overdue})` : ""}</button>
            <button className="ghost tv-link" onClick={() => navigate("/tv")}>TV mode</button>
            <button className="ghost" onClick={() => window.print()}>Print board</button>
          </div>
          {!board && <SkeletonBoard label="Loading the floor…" />}
          {board && activeTypes.length === 0 && types.length === 0 && (
            <div className="empty-board">No work order types yet. {can("wo.types") ? <a href="/admin/wo-types" onClick={(e) => { e.preventDefault(); navigate("/admin/wo-types"); }}>Add them in Admin</a> : "An Admin adds them."}</div>
          )}
          {board && filter !== "overdue" && review.length > 0 && (
            <div className="lane fai-review">
              <div className="lane-label"><b>FAI Engineering Review</b><small>failed at close</small><span className="lane-n">{review.length}</span></div>
              <div className="lane-cards">
                {review.map((o) => (
                  <div key={o.id} className={`ticket c-${o.card.typeColor}${revSel === o.id ? " sel" : ""}`}
                    onClick={() => setRevSel(revSel === o.id ? null : o.id)} onDoubleClick={() => navigate(`/work-orders/${o.id}`)}>
                    <div className="t-head">
                      <span className="t-num mono">{o.number}</span>
                      <span className="t-stamp">{o.card.typeName}</span>
                    </div>
                    <div className="t-title">{o.title}</div>
                    <div className="t-state">
                      <span className={`wstat s-${o.status.replace(/ /g, "-").toLowerCase()}`}>{o.status === "FAI review" ? "Failed · awaiting review" : "Failed · not accepted"}</span>
                    </div>
                    {o.faiResultNote && <div className="t-title">Failed by {o.faiResultByName}: {o.faiResultNote}</div>}
                    {o.status === "FAI not accepted" && o.faiDecisionNote && <div className="t-title">Not accepted by {o.faiDecidedByName}{o.faiDecidedAt && ` · ${fmtDate(o.faiDecidedAt)}`}: {o.faiDecisionNote}</div>}
                    {o.card.siteName && <div className="t-site"><small>Site</small>{o.card.siteName}</div>}
                    <div className="t-foot">
                      <div><small>Line</small>{o.card.lineName ?? "—"}</div>
                      <div><small>Part</small><span className="mono">{o.partNumber ?? "—"}</span></div>
                      <div><small>Customer</small>{o.customer ?? "—"}</div>
                    </div>
                    {revSel === o.id && (
                      <div className="t-actions no-print" onClick={(e) => e.stopPropagation()}>
                        <div className="t-row">
                          {can("fai.review") && o.status === "FAI review" && <button className="close" onClick={() => ask("fai-concession", o)}>Pass with concession</button>}
                          {can("fai.review") && o.status === "FAI review" && <button className="del" onClick={() => ask("fai-reject", o)}>Not accepted</button>}
                          <button onClick={() => navigate(`/work-orders/${o.id}`)}>Open</button>
                        </div>
                      </div>
                    )}
                  </div>
                ))}
              </div>
            </div>
          )}
          {canProjects && projects && projects.length > 0 && (
            <div className="lane">
              <div className="lane-label"><b>Projects</b><small>open now</small><span className="lane-n">{projects.length}</span></div>
              <div className="lane-cards">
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
          {board && ((can("fai.review") && review.length === 0) || (canProjects && projects?.length === 0)) && (
            <div className="lane-quiet no-print">
              {can("fai.review") && review.length === 0 && <span>✓ Nothing waiting for FAI review</span>}
              {canProjects && projects?.length === 0 && <span>No open projects</span>}
            </div>
          )}
          {board && lanes.map((lane) => (lane.items.length > 0 || lane.key !== "hold" || !!drag) && (
            <div key={lane.key} className={`lane${drag ? (dropAction(drag, lane.key) ? " drop-ok" : " drop-no") : ""}${over === lane.key ? " drop-over" : ""}`}
              onDragOver={(e) => { if (drag && dropAction(drag, lane.key)) { e.preventDefault(); e.dataTransfer.dropEffect = "move"; setOver(lane.key); } }}
              onDragLeave={(e) => { if (!e.currentTarget.contains(e.relatedTarget as Node | null)) setOver((k) => (k === lane.key ? null : k)); }}
              onDrop={(e) => { e.preventDefault(); const run = drag && dropAction(drag, lane.key); setDrag(null); setOver(null); run?.(); }}>
              <div className="lane-label"><b>{lane.label}</b><small>{lane.sub}</small><span className="lane-n">{lane.items.length}</span></div>
              <div className="lane-cards">
                {lane.items.length === 0 && <div className="lane-empty">Nothing {lane.key === "closed" ? "closed yet today" : lane.key === "new" ? "waiting" : "here"}.</div>}
                {lane.items.map((o) => {
                  const mineRunning = o.running.some((r) => r.userId === me?.id);
                  const onCrew = o.crew.some((c) => c.userId === me?.id);
                  const open = ["New", "In work"].includes(o.status);
                  return (
                    <div key={o.id} className={`ticket c-${o.typeColor}${sel === o.id ? " sel" : ""}${o.status === "Closed" ? " done" : ""}${isOverdue(o, dueToday) ? " past-due" : ""}${drag?.id === o.id ? " dragging" : ""}`}
                      onClick={() => setSel(sel === o.id ? null : o.id)} onDoubleClick={() => navigate(`/work-orders/${o.id}`)}
                      draggable={o.status !== "Closed"}
                      onDragStart={(e) => { e.dataTransfer.effectAllowed = "move"; e.dataTransfer.setData("text/plain", o.number); setSel(null); setMenu(null); setDrag(o); }}
                      onDragEnd={() => { setDrag(null); setOver(null); }}
                      onContextMenu={(e) => { e.preventDefault(); setMenu({ o, x: e.clientX, y: e.clientY }); }}>
                      <div className="t-head">
                        <span className="t-num mono">{o.number}</span>
                        <span className="t-stamp">{o.typeName}</span>
                      </div>
                      <div className="t-title">{o.title}</div>
                      {o.siteName && <div className="t-site"><small>Site</small>{o.siteName}</div>}
                      <div className="t-state">
                        {o.status === "New" && <span className="unclaimed">Unclaimed{can("wo.work") && " · tap to claim"}</span>}
                        {o.crew.length > 0 && <span className="avatars">{o.crew.slice(0, 4).map((c) => <i key={c.userId} title={c.userName} className={o.running.some((r) => r.userId === c.userId) ? "live" : ""}><Face id={c.userId} name={c.userName} /></i>)}{o.crew.length > 4 && <i>+{o.crew.length - 4}</i>}</span>}
                        {o.status === "In work" && <span className={`timer${o.running.length ? " on" : ""}`}><i />{clock(totalSeconds(o, at))}</span>}
                        {o.status === "On hold" && <span className="held">Hold: {o.holdReason}</span>}
                        {o.status === "Closed" && <span className="closed-by">✓ Closed by {o.closedByName ? initials(o.closedByName) : "—"} · {hours(o.loggedSeconds)}</span>}
                        {(o.signOffRequired || o.signedOff) && <span className={`so${o.signedOff ? " ok" : ""}`}>{o.signedOff ? "Signed off" : "Sign-off"}</span>}
                        {o.status !== "Closed" && <DueTag item={o} today={dueToday} />}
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
              <i><Face id={p.userId} name={p.userName} /></i>
              <div><b>{p.userName}</b><small className="mono">{p.workOrderNumber ?? p.activity ?? "General work"}</small></div>
              <span className="mono">{clock((at - Date.parse(p.startedAt)) / 1000).replace(/^00:/, "")}</span>
            </div>
          ))}
          <div className="aside-note">Updates every 10 seconds. Scan a traveler into the search bar to jump to its order.</div>
        </aside>
      </div>
      {dialog}
      {menu && <TicketMenu title={menu.o.number} x={menu.x} y={menu.y} items={ticketActions(menu.o)} onClose={() => setMenu(null)} />}
    </div>
  );
}

function Counter({ n, label, tone }: { n: number | undefined; label: string; tone: string }) {
  const v = useCountUp(n);
  return <div className={`counter t-${tone}`}><b>{v === undefined ? "–" : String(v).padStart(2, "0")}</b><small>{label}</small></div>;
}

type MenuItem = { label: string; run: () => void; tone?: string };

/** The right-click menu on a Floor ticket: the same actions as its buttons, at the pointer. */
function TicketMenu({ title, x, y, items, onClose }: { title: string; x: number; y: number; items: MenuItem[]; onClose: () => void }) {
  const ref = useRef<HTMLDivElement>(null);
  useEffect(() => { ref.current?.querySelector("button")?.focus(); }, []);
  useEffect(() => {
    const away = (e: Event) => { if (!ref.current?.contains(e.target as Node)) onClose(); };
    const key = (e: KeyboardEvent) => { if (e.key === "Escape") onClose(); };
    document.addEventListener("mousedown", away);
    document.addEventListener("keydown", key);
    window.addEventListener("scroll", onClose, true);
    window.addEventListener("resize", onClose);
    return () => { document.removeEventListener("mousedown", away); document.removeEventListener("keydown", key); window.removeEventListener("scroll", onClose, true); window.removeEventListener("resize", onClose); };
  }, [onClose]);
  const left = Math.max(8, Math.min(x, window.innerWidth - 228));
  const top = Math.max(8, Math.min(y, window.innerHeight - (items.length * 36 + 48)));
  return (
    <div ref={ref} className="tmenu no-print" role="menu" aria-label={`${title} actions`} style={{ left, top }} onContextMenu={(e) => e.preventDefault()}>
      <div className="tmenu-head mono">{title}</div>
      {items.map((i) => <button key={i.label} type="button" role="menuitem" className={i.tone} onClick={() => { onClose(); i.run(); }}>{i.label}</button>)}
    </div>
  );
}
