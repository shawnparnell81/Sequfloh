import { useEffect, useState, type ReactNode } from "react";
import { Link } from "react-router-dom";
import { api } from "../../lib/api";
import { todayYmd } from "../../lib/wo";
import { Hero } from "../../components/Hero";
import { pareto, periodStart, PERIODS, type Dashboard } from "../../lib/quality";

/** Quality at a glance: what is open, what is late, what failed, and which parts NCRs keep landing on. */
export function QualityDashboard() {
  const [days, setDays] = useState<number>(PERIODS[0]);
  const [data, setData] = useState<Dashboard | null>(null);
  const [error, setError] = useState("");

  useEffect(() => {
    let live = true;
    setError("");
    api<Dashboard>(`/api/quality/dashboard?${new URLSearchParams({ days: String(days), today: todayYmd(), from: periodStart(days) })}`)
      .then((d) => { if (live) setData(d); })
      .catch((e) => { if (live) setError((e as Error).message); });
    return () => { live = false; };
  }, [days]);

  const { ncr, inspections: insp, workOrders: wo } = data ?? {};
  const faiDone = (wo?.faiPass ?? 0) + (wo?.faiFail ?? 0);
  const rows = ncr ? pareto(ncr.byPart, ncr.otherCount) : [];
  const max = Math.max(1, ...rows.map((r) => r.count));

  return (
    <>
      <Hero title="Quality Dashboard" kicker="Open, late and failed at a glance"
        actions={
          <div className="chips-filter" role="group" aria-label="Period">
            {PERIODS.map((p) => <button key={p} type="button" className={p === days ? "on" : ""} aria-pressed={p === days} onClick={() => setDays(p)}>{p === 365 ? "1 year" : `${p} days`}</button>)}
          </div>
        } />
      <section className="content qd">
        {error && <div className="error">{error}</div>}
        {!data && !error && <p className="muted">Loading…</p>}
        {data && (
          <>
            <div className="qd-tiles">
              {ncr && <>
                <Tile to="/m/ncr" n={ncr.open} label="Open NCRs" />
                <Tile to="/m/ncr" n={ncr.needsDecision} label="NCRs needing a decision" tone={ncr.needsDecision > 0 ? "red" : undefined} />
              </>}
              {wo && <>
                <Tile to="/work-orders" n={wo.overdue} label="Overdue work orders" tone={wo.overdue > 0 ? "red" : undefined} />
                <Tile to="/work-orders" n={wo.onHold} label="Work orders on hold" />
                <Tile to="/m/fai" n={wo.faiReview} label="FAI waiting for review" />
              </>}
              {insp && <>
                <Tile to="/m/inspection" n={insp.overdue} label="Overdue inspections" tone={insp.overdue > 0 ? "red" : undefined} />
                <Tile to="/m/inspection" n={insp.open} label="Open inspections" />
              </>}
            </div>

            <div className="section-label">Last {data.days === 365 ? "year" : `${data.days} days`} <span className="muted">since {data.since}</span></div>
            <div className="qd-grid">
              {ncr && (
                <Card title="NCRs by part" note={`${ncr.opened} opened · ${ncr.quantity} pieces affected`}>
                  {rows.length === 0 ? <p className="muted">No NCRs in this period.</p> : (
                    <table className="qd-pareto">
                      <thead><tr><th>Part</th><th>NCRs</th><th aria-label="Bar" /><th>Running %</th></tr></thead>
                      <tbody>{rows.map((r) => (
                        <tr key={r.label}>
                          <td className="mono">{r.label}</td>
                          <td className="mono">{r.count}</td>
                          <td className="qd-bar-cell"><span className="qd-bar" style={{ width: `${(r.count / max) * 100}%` }} /></td>
                          <td className="mono">{r.cumulative}%</td>
                        </tr>
                      ))}</tbody>
                    </table>
                  )}
                </Card>
              )}
              {ncr && (
                <Card title="NCR decisions" note="Decided NCRs opened in this period">
                  <Counts items={ncr.dispositions} empty="No decisions yet." />
                </Card>
              )}
              {wo && (
                <Card title="FAI results" note={`${wo.closed} work orders closed`}>
                  {faiDone === 0 ? <p className="muted">No FAI results in this period.</p> : (
                    <>
                      <div className="qd-big">{Math.round((wo.faiPass / faiDone) * 100)}%<small> passed</small></div>
                      <Counts items={[{ name: "Pass", count: wo.faiPass }, { name: "Fail", count: wo.faiFail }]} />
                    </>
                  )}
                </Card>
              )}
              {insp && (
                <Card title="Inspections" note={`${insp.requested} requested · ${insp.done} done`}>
                  <Counts items={insp.results} empty="No results picked yet." />
                  {insp.critical + insp.major + insp.minor > 0 && (
                    <p className="qd-defects">Defects found: <b>{insp.critical}</b> critical · <b>{insp.major}</b> major · <b>{insp.minor}</b> minor</p>
                  )}
                </Card>
              )}
            </div>
          </>
        )}
      </section>
    </>
  );
}

function Tile({ to, n, label, tone }: { to: string; n: number; label: string; tone?: "red" }) {
  return <Link to={to} className={`counter qd-tile${tone ? ` t-${tone}` : ""}`}><b>{n}</b><small>{label}</small></Link>;
}

function Card({ title, note, children }: { title: string; note?: string; children: ReactNode }) {
  return <div className="qd-card"><h3>{title}</h3>{note && <p className="muted">{note}</p>}{children}</div>;
}

function Counts({ items, empty }: { items: { name: string | null; count: number }[]; empty?: string }) {
  if (items.length === 0) return <p className="muted">{empty}</p>;
  return <ul className="qd-counts">{items.map((i) => <li key={i.name ?? ""}><span>{i.name ?? "—"}</span><b className="mono">{i.count}</b></li>)}</ul>;
}
