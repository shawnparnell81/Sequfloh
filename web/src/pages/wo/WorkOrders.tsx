import { useEffect, useMemo, useState } from "react";
import { useNavigate } from "react-router-dom";
import { api } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import { byDue, hours, initials, isOverdue, todayYmd, totalSeconds, type WoCard, type WoType } from "../../lib/wo";
import { DueTag } from "../../components/DueTag";
import { Hero } from "../../components/Hero";
import { NewInspectionButton } from "../../lib/floor";
import { fmtDate } from "../admin/AdminFrame";

const STATUSES = [["open", "Open"], ["overdue", "Overdue"], ["New", "New"], ["In work", "In work"], ["On hold", "On hold"], ["FAI review", "FAI review"], ["FAI not accepted", "FAI not accepted"], ["Closed", "Closed"], ["Cancelled", "Cancelled"], ["", "All"]] as const;

export function WorkOrders() {
  const { can } = useAuth();
  const navigate = useNavigate();
  const [rows, setRows] = useState<WoCard[] | null>(null);
  const [types, setTypes] = useState<WoType[]>([]);
  const [status, setStatus] = useState("open");
  const [typeId, setTypeId] = useState("");
  const [q, setQ] = useState("");
  const [sort, setSort] = useState<"newest" | "due">("newest");
  const [error, setError] = useState("");

  useEffect(() => { api<WoType[]>("/api/wo-types").then(setTypes).catch(() => undefined); }, []);
  useEffect(() => {
    const t = setTimeout(() => {
      const p = new URLSearchParams({ status: status === "overdue" ? "open" : status, ...(typeId && { typeId }), ...(q.trim() && { q: q.trim() }) });
      api<WoCard[]>(`/api/wo?${p}`).then(setRows).catch((e) => setError(e.message));
    }, 180);
    return () => clearTimeout(t);
  }, [status, typeId, q]);
  const today = todayYmd();
  const shown = useMemo(() => {
    if (!rows) return null;
    const list = status === "overdue" ? rows.filter((o) => isOverdue(o, today)) : rows;
    return sort === "due" || status === "overdue" ? [...list].sort(byDue) : list;
  }, [rows, status, sort, today]);
  const exportUrl = (format: string) => `/api/wo/export?${new URLSearchParams({ format, status: status === "overdue" ? "open" : status, ...(typeId && { typeId }), ...(q.trim() && { q: q.trim() }) })}`;

  return (
    <>
      <Hero compact title="Work Orders" kicker="Every type · every status" actions={<><NewInspectionButton />{can("wo.create") && <button className="btn primary" onClick={() => navigate("/work-orders/new")}>+ New work order</button>}</>} />
      <section className="content">
        {error && <div className="error">{error}</div>}
        <div className="pm-tools no-print">
          <input className="pm-search" type="search" placeholder="Number, description, part or customer" value={q} onChange={(e) => setQ(e.target.value)} />
          <div className="chips-filter">{STATUSES.map(([k, l]) => <button key={l} className={status === k ? "on" : ""} onClick={() => setStatus(k)}>{l}</button>)}</div>
          <select value={typeId} onChange={(e) => setTypeId(e.target.value)} aria-label="Type"><option value="">Every type</option>{types.map((t) => <option key={t.id} value={t.id}>{t.name}{t.isActive ? "" : " (off)"}</option>)}</select>
          <select value={sort} onChange={(e) => setSort(e.target.value as "newest" | "due")} aria-label="Sort"><option value="newest">Newest first</option><option value="due">Due date</option></select>
          <span className="count">{shown?.length ?? 0} orders</span>
          <span className="spacer" />
          <a className="btn ghost" href={exportUrl("csv")}>Export CSV</a>
          <a className="btn ghost" href={exportUrl("xlsx")}>Export Excel</a>
          <button className="btn ghost" onClick={() => window.print()}>Print</button>
        </div>
        {shown && shown.length === 0 && <div className="empty-board">No work orders match.</div>}
        {shown && shown.length > 0 && (
          <table className="grid-table wo-table">
            <thead><tr><th>Number</th><th>Type</th><th>Description</th><th>Part</th><th>Line</th><th>Priority</th><th>Due</th><th>Status</th><th>Crew</th><th className="num">Time</th><th>Created</th><th>Closed by</th></tr></thead>
            <tbody>{shown.map((o) => (
              <tr key={o.id} onClick={() => navigate(`/work-orders/${o.id}`)}>
                <td className="strong mono">{o.number}</td>
                <td><span className={`typetag c-${o.typeColor}`}>{o.typeName}</span></td>
                <td>{o.title}</td>
                <td className="mono">{o.partNumber ?? "—"}</td>
                <td>{o.lineName ?? "—"}</td>
                <td><span className={`prio p-${(o.priority ?? "Normal").toLowerCase()}`}>{o.priority}</span></td>
                <td>{o.dueDate ? <DueTag item={o} today={today} /> : "—"}</td>
                <td><span className={`wstat s-${o.status.replace(/ /g, "-").toLowerCase()}`}>{o.status}</span>{(o.signOffRequired || o.signedOff) && <span className={`so${o.signedOff ? " ok" : ""}`}>{o.signedOff ? "Signed" : "Sign-off"}</span>}</td>
                <td><span className="avatars">{o.crew.slice(0, 4).map((c) => <i key={c.userId} title={c.userName}>{initials(c.userName)}</i>)}</span></td>
                <td className="num mono">{hours(totalSeconds(o, Date.now()))}</td>
                <td>{fmtDate(o.createdAt)}</td>
                <td>{o.closedByName ?? "—"}</td>
              </tr>))}</tbody>
          </table>
        )}
      </section>
    </>
  );
}
