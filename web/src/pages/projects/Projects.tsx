import { useEffect, useState } from "react";
import { useNavigate } from "react-router-dom";
import { api } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import { hrs, money, type ProjectRow } from "../../lib/projects";
import { Hero } from "../../components/Hero";
import { fmtDate } from "../admin/AdminFrame";
import { SkeletonRows } from "../../components/Skeleton";
import { EmptyState } from "../../components/EmptyState";

const STATUSES = [["Open", "Open"], ["Closed", "Closed"], ["Cancelled", "Cancelled"], ["", "All"]] as const;

export function Projects() {
  const { can } = useAuth();
  const navigate = useNavigate();
  const [rows, setRows] = useState<ProjectRow[] | null>(null);
  const [status, setStatus] = useState("Open");
  const [q, setQ] = useState("");
  const [error, setError] = useState("");
  useEffect(() => {
    const t = setTimeout(() => {
      const p = new URLSearchParams({ ...(status && { status }), ...(q.trim() && { q: q.trim() }) });
      api<ProjectRow[]>(`/api/projects?${p}`).then(setRows).catch((e) => setError(e.message));
    }, 180);
    return () => clearTimeout(t);
  }, [status, q]);

  return (
    <>
      <Hero compact title="Projects" kicker="Work orders · time · chargebacks" actions={can("projects.edit") && <button className="btn primary" onClick={() => navigate("/projects/new")}>+ New project</button>} />
      <section className="content">
        {error && <div className="error">{error}</div>}
        <div className="pm-tools no-print">
          <input className="pm-search" type="search" placeholder="Name, reference or customer" value={q} onChange={(e) => setQ(e.target.value)} />
          <div className="chips-filter">{STATUSES.map(([k, l]) => <button key={l} className={status === k ? "on" : ""} onClick={() => setStatus(k)}>{l}</button>)}</div>
          <span className="count">{rows?.length ?? 0} projects</span>
          <span className="spacer" />
          <button className="btn ghost" onClick={() => window.print()}>Print</button>
        </div>
        {!rows && <SkeletonRows />}
        {rows && rows.length === 0 && <EmptyState icon="folder" title="No projects match" hint={q || status !== "Open" ? "Try a different search or status." : can("projects.edit") ? "Make one with + New project." : undefined} action={(q || status !== "Open") ? <button className="btn ghost" onClick={() => { setQ(""); setStatus("Open"); }}>Clear filters</button> : undefined} />}
        {rows && rows.length > 0 && (
          <table className="grid-table proj-table">
            <thead><tr><th>Project</th><th>Reference</th><th>Customer</th><th>Status</th><th className="num">Orders</th><th className="num">Open</th><th className="num">People h</th><th className="num">Crew h</th><th className="num">Total h</th><th className="num">Cost lines</th><th>Created</th></tr></thead>
            <tbody>{rows.map((p) => (
              <tr key={p.id} onClick={() => navigate(`/projects/${p.id}`)}>
                <td className="strong">{p.name}{p.running > 0 && <b className="live-t"> · {p.running} on now</b>}</td>
                <td className="mono">{p.reference ?? "—"}</td><td>{p.customer ?? "—"}</td>
                <td><span className={`pstat s-${p.status.toLowerCase()}`}>{p.status}</span></td>
                <td className="num mono">{p.orders}</td><td className="num mono">{p.openOrders}</td>
                <td className="num mono">{hrs(p.peopleHours)}</td><td className="num mono">{hrs(p.crewHours)}</td><td className="num mono strong">{hrs(p.totalHours)}</td>
                <td className="num mono">{money(p.costTotal)}</td><td>{fmtDate(p.createdAt)}</td>
              </tr>))}</tbody>
          </table>
        )}
      </section>
    </>
  );
}
