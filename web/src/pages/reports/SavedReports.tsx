import { useEffect, useState } from "react";
import { useNavigate } from "react-router-dom";
import { api } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import { KINDS, REPORT_TABS, kindLabel, type ReportKind, type ReportRow } from "../../lib/reports";
import { Hero, OwnedStrip } from "../../components/Hero";
import { fmtDate } from "../admin/AdminFrame";
import { SkeletonRows } from "../../components/Skeleton";
import { EmptyState } from "../../components/EmptyState";

/** The list of saved monthly, time or work order reports. */
export function SavedReports({ kind }: { kind: ReportKind }) {
  const { can } = useAuth();
  const navigate = useNavigate();
  const k = KINDS.find((x) => x.key === kind)!;
  const [rows, setRows] = useState<ReportRow[] | null>(null);
  const [status, setStatus] = useState("Active");
  const [q, setQ] = useState("");
  const [error, setError] = useState("");
  useEffect(() => {
    setRows(null);
    const t = setTimeout(() => {
      const p = new URLSearchParams({ kind, ...(status && { status }), ...(q.trim() && { q: q.trim() }) });
      api<ReportRow[]>(`/api/reports?${p}`).then(setRows).catch((e) => setError(e.message));
    }, 180);
    return () => clearTimeout(t);
  }, [kind, status, q]);
  const tabs = REPORT_TABS.filter((t) => (t.path === "/reports" ? can("chargebacks.view") : can("reports.view"))).map((t) => ({ ...t, on: t.path === k.path }));
  return (
    <>
      <Hero compact title={`${k.label} Reports`} kicker={k.blurb} actions={can("reports.edit") && <button className="btn primary" onClick={() => navigate(`/reports/r/new?kind=${kind}`)}>+ New {kindLabel(kind).toLowerCase()}</button>} />
      <OwnedStrip active={k.path} items={tabs} />
      <section className="content">
        {error && <div className="error">{error}</div>}
        <div className="pm-tools no-print">
          <input className="pm-search" type="search" placeholder="Report number, title, period or notes" value={q} onChange={(e) => setQ(e.target.value)} />
          <div className="chips-filter">{([["Active", "Active"], ["Cancelled", "Cancelled"], ["", "All"]] as const).map(([v, l]) => <button key={l} className={status === v ? "on" : ""} onClick={() => setStatus(v)}>{l}</button>)}</div>
          <span className="count">{rows?.length ?? 0} reports</span>
          <span className="spacer" />
          <button className="btn ghost" onClick={() => window.print()}>Print</button>
        </div>
        {!rows && <SkeletonRows />}
        {rows && rows.length === 0 && <EmptyState icon="chart" title={`No ${kindLabel(kind).toLowerCase()}s yet`} hint={can("reports.edit") ? "Make one with the button above." : undefined} />}
        {rows && rows.length > 0 && (
          <table className="grid-table">
            <thead><tr><th>Report</th><th>Title</th><th>Period</th><th>Status</th><th>Created</th></tr></thead>
            <tbody>{rows.map((r) => (
              <tr key={r.id} onClick={() => navigate(`/reports/r/${r.id}`)}>
                <td className="strong mono">{kindLabel(r.kind)} {r.seq}</td><td>{r.title}</td><td>{r.periodLabel}</td>
                <td><span className={`pstat s-${r.status.toLowerCase()}`}>{r.status}</span></td><td>{fmtDate(r.createdAt)}{r.createdByName && ` · ${r.createdByName}`}</td>
              </tr>))}</tbody>
          </table>
        )}
        <p className="hint no-print">A saved report keeps its period, filters, sections and notes. Its figures are worked out from the work orders and timesheets each time it's opened, printed or exported.</p>
      </section>
    </>
  );
}
