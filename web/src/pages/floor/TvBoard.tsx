import { useCallback, useEffect, useRef, useState } from "react";
import { useNavigate } from "react-router-dom";
import { api } from "../../lib/api";
import { clock, isOverdue, todayYmd, totalSeconds, type Board, type WoCard } from "../../lib/wo";
import { fmtWeekdayDay } from "../../lib/dates";

const LANES = [["New", "New"], ["In work", "In work"], ["On hold", "On hold"], ["Closed", "Closed today"]] as const;

/** The floor board for a wall screen: big type, no menus, refreshes itself. Read only. */
export function TvBoard() {
  const navigate = useNavigate();
  const [board, setBoard] = useState<Board | null>(null);
  const [stale, setStale] = useState(false);
  const [now, setNow] = useState(Date.now());
  const skew = useRef(0);
  const load = useCallback(() => {
    const since = new Date(); since.setHours(0, 0, 0, 0);
    return api<Board>(`/api/wo/board?since=${encodeURIComponent(since.toISOString())}`)
      .then((b) => { skew.current = Date.parse(b.serverNow) - Date.now(); setBoard(b); setStale(false); })
      .catch(() => setStale(true));
  }, []);
  useEffect(() => {
    load();
    const p = setInterval(load, 10_000), t = setInterval(() => setNow(Date.now()), 1000);
    return () => { clearInterval(p); clearInterval(t); };
  }, [load]);

  const today = todayYmd(new Date(now));
  const orders = board?.orders ?? [];
  const late = orders.filter((o) => isOverdue(o, today)).length;
  return (
    <div className="tv">
      <header>
        <h1>Shop Floor</h1>
        <span className="tv-date">{fmtWeekdayDay(new Date(now))} · {new Date(now).toLocaleTimeString([], { hour: "numeric", minute: "2-digit" })}</span>
        {late > 0 && <span className="tv-late">{late} overdue</span>}
        {stale && <span className="tv-late">Not updating. Check the connection.</span>}
        <span className="spacer" />
        <button type="button" className="btn" onClick={() => { if (document.fullscreenElement) void document.exitFullscreen(); else void document.documentElement.requestFullscreen(); }}>Full screen</button>
        <button type="button" className="btn" onClick={() => { if (document.fullscreenElement) void document.exitFullscreen(); navigate("/"); }}>Exit TV mode</button>
      </header>
      <div className="tv-lanes">
        {LANES.map(([status, label]) => {
          const items = orders.filter((o) => o.status === status);
          return (
            <section key={status} className={`tv-lane s-${status.replace(/ /g, "-").toLowerCase()}`}>
              <h2>{label}<b>{items.length}</b></h2>
              <div className="tv-cards">{items.map((o) => <TvCard key={o.id} o={o} today={today} at={now + skew.current} />)}</div>
            </section>
          );
        })}
      </div>
    </div>
  );
}

function TvCard({ o, today, at }: { o: WoCard; today: string; at: number }) {
  const late = isOverdue(o, today);
  return (
    <article className={`tv-card c-${o.typeColor}${late ? " late" : ""}`}>
      <div className="tv-num mono">{o.number}<em>{o.typeName}</em></div>
      {o.partNumber && <div className="tv-part mono">{o.partNumber}</div>}
      <div className="tv-title">{o.title}</div>
      <div className="tv-foot">
        <span>{o.crew.length ? o.crew.map((c) => c.userName).join(", ") : "Unclaimed"}</span>
        {o.status === "In work" && <b className="mono">{clock(totalSeconds(o, at))}</b>}
        {o.status === "On hold" && o.holdReason && <b>{o.holdReason}</b>}
        {late && <b className="tv-late">Overdue</b>}
      </div>
    </article>
  );
}
