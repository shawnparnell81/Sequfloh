import { useEffect, useState } from "react";
import { useNavigate } from "react-router-dom";
import { api } from "../../lib/api";
import { NewInspectionButton } from "../../lib/floor";
import { Hero } from "../../components/Hero";
import { fmtDate } from "../admin/AdminFrame";
import { DueTag } from "../../components/DueTag";
import { todayYmd } from "../../lib/wo";
import { PrintButton } from "../../components/RecordBar";
import { SkeletonRows } from "../../components/Skeleton";
import { EmptyState } from "../../components/EmptyState";

type Row = { id: string; number: string; partNumber: string | null; partDescription: string | null; quantity: number | null; reason: string | null; priority: string; status: string;
  requestedByName: string; assignedUserName: string | null; siteName: string | null; workOrderNumber: string | null; createdAt: string; requestedDate: string | null };
const STATUSES = [["open", "Open"], ["Done", "Done"], ["Cancelled", "Cancelled"], ["", "All"]] as const;

export function Inspections() {
  const navigate = useNavigate();
  const [rows, setRows] = useState<Row[] | null>(null);
  const [status, setStatus] = useState("open");
  const [q, setQ] = useState("");
  const [error, setError] = useState("");
  const today = todayYmd();
  useEffect(() => {
    const t = setTimeout(() => {
      const p = new URLSearchParams({ ...(status && { status }), ...(q.trim() && { q: q.trim() }) });
      api<Row[]>(`/api/inspections?${p}`).then(setRows).catch((e) => setError(e.message));
    }, 180);
    return () => clearTimeout(t);
  }, [status, q]);
  return (
    <>
      <Hero compact title="Inspection Requests" kicker="Highest priority first" actions={<NewInspectionButton />} />
      <section className="content">
        {error && <div className="error">{error}</div>}
        <div className="pm-tools no-print">
          <input className="pm-search" type="search" placeholder="Number, part or reason" value={q} onChange={(e) => setQ(e.target.value)} />
          <div className="chips-filter">{STATUSES.map(([k, l]) => <button key={l} className={status === k ? "on" : ""} onClick={() => setStatus(k)}>{l}</button>)}</div>
          <span className="count">{rows?.length ?? 0} requests</span>
          <span className="spacer" /><PrintButton />
        </div>
        {!rows && <SkeletonRows />}
        {rows && rows.length === 0 && <EmptyState icon="search" title="No inspection requests match" hint={q || status !== "open" ? "Try a different search or status." : "Nothing waiting for inspection."} action={(q || status !== "open") ? <button className="btn ghost" onClick={() => { setQ(""); setStatus("open"); }}>Clear filters</button> : undefined} />}
        {rows && rows.length > 0 && (
          <table className="grid-table wo-table">
            <thead><tr><th>Number</th><th>Part</th><th className="num">Qty</th><th>Reason</th><th>Priority</th><th>Status</th><th>Assigned</th><th>Site</th><th>Work order</th><th>Needed by</th><th>Requested</th></tr></thead>
            <tbody>{rows.map((r) => (
              <tr key={r.id} onClick={() => navigate(`/inspections/${r.id}`)}>
                <td className="strong mono">{r.number}</td>
                <td className="mono">{r.partNumber ?? "—"}</td>
                <td className="num">{r.quantity ?? "—"}</td>
                <td>{r.reason ?? "—"}</td>
                <td><span className={`prio p-${r.priority.toLowerCase()}`}>{r.priority}</span></td>
                <td><span className={`wstat s-${r.status.replace(" ", "-").toLowerCase()}`}>{r.status}</span></td>
                <td>{r.assignedUserName ?? "—"}</td>
                <td>{r.siteName ?? ""}</td>
                <td className="mono">{r.workOrderNumber ?? "—"}</td>
                <td>{r.requestedDate ? <DueTag item={{ status: r.status, dueDate: r.requestedDate }} today={today} /> : "—"}</td>
                <td>{fmtDate(r.createdAt)} · {r.requestedByName}</td>
              </tr>))}</tbody>
          </table>
        )}
      </section>
    </>
  );
}
