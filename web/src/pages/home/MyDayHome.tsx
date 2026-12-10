import { useCallback, useEffect, useState } from "react";
import { Link, useNavigate } from "react-router-dom";
import { api } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import { NOTICE_LABEL, type Notice } from "../../lib/notices";
import type { ConvRow } from "../../lib/messages";
import { clock, todayYmd, type WoCard } from "../../lib/wo";
import { Hero } from "../../components/Hero";
import { DueTag } from "../../components/DueTag";

type Running = { workOrderId: string | null; workOrderNumber: string | null; projectName: string | null; activity: string | null; source: string; startedAt: string } | null;

const greeting = (h: number) => (h < 12 ? "Good morning" : h < 17 ? "Good afternoon" : "Good evening");

/** One screen with what's yours today: the job you're clocked on, what needs you, your open orders and unread messages. */
export function MyDayHome() {
  const { state, can } = useAuth();
  const navigate = useNavigate();
  const me = state.status === "signedIn" ? state.me : null;
  const [running, setRunning] = useState<Running>(null);
  const [notices, setNotices] = useState<Notice[] | null>(null);
  const [orders, setOrders] = useState<WoCard[] | null>(null);
  const [convs, setConvs] = useState<ConvRow[] | null>(null);
  const [now, setNow] = useState(Date.now());
  const canWo = can("wo.view"), canMsg = can("messages.use");

  const load = useCallback(() => {
    const today = todayYmd();
    api<{ running: Running }>("/api/time/running").then((r) => setRunning(r.running)).catch(() => undefined);
    api<{ items: Notice[] }>(`/api/notifications?today=${today}`).then((r) => setNotices(r.items.filter((n) => n.kind !== "assigned"))).catch(() => setNotices([]));
    if (canWo) api<WoCard[]>(`/api/wo?mine=true&status=open&sort=due&today=${today}`).then(setOrders).catch(() => setOrders([]));
    if (canMsg) api<ConvRow[]>("/api/messages/conversations").then((l) => setConvs(l.filter((c) => c.unread > 0))).catch(() => setConvs([]));
  }, [canWo, canMsg]);
  useEffect(() => {
    load();
    const tick = setInterval(() => setNow(Date.now()), 1000);
    const poll = setInterval(load, 60000);
    window.addEventListener("torqd:clock", load);
    return () => { clearInterval(tick); clearInterval(poll); window.removeEventListener("torqd:clock", load); };
  }, [load]);

  const first = me?.displayName.split(/\s+/)[0] ?? "";
  const date = new Date(now).toLocaleDateString("en-US", { weekday: "long", month: "long", day: "numeric" });
  const onJob = running && running.source !== "pause" ? running : null;
  const today = todayYmd();

  return (
    <>
      <Hero compact title="My Day" kicker={`${greeting(new Date(now).getHours())}${first ? `, ${first}` : ""} · ${date}`} />
      <section className="content fill myday-home">
        <div className="md-card md-clock">
          <h3>Clocked on</h3>
          {onJob ? (
            <div className="md-job">
              <span className="dot on" />
              {onJob.workOrderId ? <Link to={`/work-orders/${onJob.workOrderId}`} className="mono strong">{onJob.workOrderNumber}</Link> : <b>{onJob.projectName ?? onJob.activity ?? "General work"}</b>}
              <b className="mono md-timer">{clock((now - Date.parse(onJob.startedAt)) / 1000)}</b>
            </div>
          ) : <p className="md-empty">You're not clocked on a job.{canWo && <> Pick one on the <Link to="/">Floor</Link>.</>}</p>}
        </div>

        <div className="md-card">
          <h3>Needs you {notices && notices.length > 0 && <span className="md-count">{notices.length}</span>}</h3>
          {notices === null ? <p className="md-empty">Loading…</p>
            : notices.length === 0 ? <p className="md-empty">Nothing is waiting on you. Nice.</p>
            : <ul className="md-list">{notices.slice(0, 8).map((n) => (
              <li key={n.key}><button type="button" onClick={() => navigate(n.link)}>
                <span className={`bell-kind k-${n.kind}`}>{NOTICE_LABEL[n.kind]}</span><b>{n.title}</b>{n.detail && <small>{n.detail}</small>}
              </button></li>))}</ul>}
          {notices && notices.length > 8 && <p className="md-more">{notices.length - 8} more in the bell.</p>}
        </div>

        {canWo && (
          <div className="md-card md-wide">
            <h3>My open work orders {orders && orders.length > 0 && <span className="md-count">{orders.length}</span>}<span className="spacer" /><Link to="/work-orders" className="md-link">All work orders →</Link></h3>
            {orders === null ? <p className="md-empty">Loading…</p>
              : orders.length === 0 ? <p className="md-empty">No open orders have you on the crew.</p>
              : <ul className="md-list">{orders.slice(0, 12).map((o) => (
                <li key={o.id}><button type="button" onClick={() => navigate(`/work-orders/${o.id}`)}>
                  <span className="mono strong">{o.number}</span>
                  <span className={`typetag c-${o.typeColor}`}>{o.typeName}</span>
                  <span className="md-title">{o.title}{o.siteName ? ` · ${o.siteName}` : ""}</span>
                  {o.dueDate && <DueTag item={o} today={today} />}
                  <span className={`wstat s-${o.status.replace(/ /g, "-").toLowerCase()}`}>{o.status}</span>
                </button></li>))}</ul>}
          </div>
        )}

        {canMsg && (
          <div className="md-card">
            <h3>Unread messages {convs && convs.length > 0 && <span className="md-count">{convs.reduce((a, c) => a + c.unread, 0)}</span>}</h3>
            {convs === null ? <p className="md-empty">Loading…</p>
              : convs.length === 0 ? <p className="md-empty">You're all caught up.</p>
              : <ul className="md-list">{convs.slice(0, 6).map((c) => (
                <li key={c.id}><button type="button" onClick={() => navigate(`/messages/${c.id}`)}>
                  <b>{c.name}</b><small>{c.lastFrom && `${c.lastFrom}: `}{c.preview}</small><span className="md-count">{c.unread}</span>
                </button></li>))}</ul>}
          </div>
        )}
      </section>
    </>
  );
}
