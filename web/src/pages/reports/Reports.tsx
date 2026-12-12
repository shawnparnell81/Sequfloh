import { useEffect, useState } from "react";
import { useNavigate } from "react-router-dom";
import { api } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import { hrs, money, scopeLabel, type CbRow } from "../../lib/projects";
import { Hero, OwnedStrip } from "../../components/Hero";
import { REPORT_TABS } from "../../lib/reports";
import { fmtDate } from "../admin/AdminFrame";
import { SkeletonRows } from "../../components/Skeleton";
import { EmptyState } from "../../components/EmptyState";

export function Reports() {
  const { can } = useAuth();
  const navigate = useNavigate();
  const [rows, setRows] = useState<CbRow[] | null>(null);
  const [status, setStatus] = useState("Active");
  const [q, setQ] = useState("");
  const [error, setError] = useState("");
  useEffect(() => {
    const t = setTimeout(() => {
      const p = new URLSearchParams({ ...(status && { status }), ...(q.trim() && { q: q.trim() }) });
      api<CbRow[]>(`/api/chargebacks?${p}`).then(setRows).catch((e) => setError(e.message));
    }, 180);
    return () => clearTimeout(t);
  }, [status, q]);
  return (
    <>
      <Hero compact title="Chargeback Reports" kicker="Sequfloh's rules · totals from the linked work orders" actions={can("chargebacks.edit") && <button className="btn primary" onClick={() => navigate("/reports/chargebacks/new")}>+ New chargeback</button>} />
      <OwnedStrip active="/reports" items={REPORT_TABS.filter((t) => t.path === "/reports" || can("reports.view")).map((t) => ({ ...t, on: t.path === "/reports" }))} />
      <section className="content">
        {error && <div className="error">{error}</div>}
        <div className="pm-tools no-print">
          <input className="pm-search" type="search" placeholder="Report number, title, supplier, order or part" value={q} onChange={(e) => setQ(e.target.value)} />
          <div className="chips-filter">{([["Active", "Active"], ["Cancelled", "Cancelled"], ["", "All"]] as const).map(([k, l]) => <button key={l} className={status === k ? "on" : ""} onClick={() => setStatus(k)}>{l}</button>)}</div>
          <span className="count">{rows?.length ?? 0} reports</span>
          <span className="spacer" />
          <button className="btn ghost" onClick={() => window.print()}>Print</button>
        </div>
        {!rows && <SkeletonRows />}
        {rows && rows.length === 0 && <EmptyState icon="chart" title="No chargeback reports match" hint={q || status !== "Active" ? "Try a different search or status." : "Start one from the button above."} action={(q || status !== "Active") ? <button className="btn ghost" onClick={() => { setQ(""); setStatus("Active"); }}>Clear filters</button> : undefined} />}
        {rows && rows.length > 0 && (
          <table className="grid-table">
            <thead><tr><th>Report</th><th>Title</th><th>Covers</th><th>Supplier</th><th>Part</th><th className="num">Hours</th><th className="num">Total</th><th>Status</th><th>Created</th></tr></thead>
            <tbody>{rows.map((r) => (
              <tr key={r.id} onClick={() => navigate(`/reports/chargebacks/${r.id}`)}>
                <td className="strong mono">Chargeback {r.seq}</td><td>{r.title}</td><td>{scopeLabel(r)}</td><td>{r.supplier ?? "—"}</td><td className="mono">{r.partNumber ?? "—"}</td>
                <td className="num mono">{hrs(r.totalHours)}</td><td className="num mono strong">{money(r.total)}</td>
                <td><span className={`pstat s-${r.status.toLowerCase()}`}>{r.status}</span></td><td>{fmtDate(r.createdAt)}{r.createdByName && ` · ${r.createdByName}`}</td>
              </tr>))}</tbody>
          </table>
        )}
      </section>
    </>
  );
}
