import { useEffect, useState } from "react";
import { api, type AuditRec } from "../../lib/api";
import { ChangeList } from "../../components/ChangeHistory";
import { PrintButton } from "../../components/RecordBar";
import { AdminFrame, fmtDate } from "./AdminFrame";

/** Admin only. Every create, edit, delete and cancel, with who, when and what changed. Always on; nobody can edit or remove a line. */
export function Audit() {
  const [rows, setRows] = useState<AuditRec[]>([]);
  const [q, setQ] = useState("");
  const [type, setType] = useState("");
  const [from, setFrom] = useState("");
  const [to, setTo] = useState("");
  const [error, setError] = useState("");

  const load = async () => {
    const p = new URLSearchParams({ take: "500" });
    if (q.trim()) p.set("q", q.trim());
    if (type) p.set("type", type);
    if (from) p.set("from", from);
    if (to) p.set("to", to);
    setRows(await api<AuditRec[]>(`/api/admin/audit?${p}`));
  };
  useEffect(() => {
    const t = window.setTimeout(() => { load().catch((e) => setError(e.message)); }, 250);
    return () => window.clearTimeout(t);
  }, [q, type, from, to]);

  const types = [...new Set(rows.map((r) => r.entityType))].sort();
  return (
    <AdminFrame title="Audit trail">
      {error && <div className="error">{error}</div>}
      <p className="muted">Every change is recorded automatically: who made it, when, which record, and what changed from what. It is always on and can't be turned off, edited or deleted.</p>
      <div className="audit-filters no-print">
        <input type="search" placeholder="Search a person, record or value" value={q} onChange={(e) => setQ(e.target.value)} />
        <select value={type} onChange={(e) => setType(e.target.value)} aria-label="Record type">
          <option value="">All record types</option>
          {[...new Set([...types, ...(type ? [type] : [])])].sort().map((t) => <option key={t} value={t}>{t.replace(/-/g, " ")}</option>)}
        </select>
        <label>From <input type="date" value={from} onChange={(e) => setFrom(e.target.value)} /></label>
        <label>To <input type="date" value={to} onChange={(e) => setTo(e.target.value)} /></label>
      </div>
      <div className="list-tools"><span className="count">{rows.length} entries</span><PrintButton /></div>
      {rows.length === 0 && <p className="muted">Nothing recorded for this search.</p>}
      {rows.length > 0 && (
        <table className="grid-table">
          <thead><tr><th>When</th><th>Who</th><th>Action</th><th>What</th></tr></thead>
          <tbody>
            {rows.map((a) => (
              <tr key={a.id} className="static">
                <td className="mono nowrap">{fmtDate(a.at)}</td>
                <td>{a.userName ?? "System"}</td>
                <td><span className={`act a-${a.action}`}>{a.action}</span></td>
                <td>{a.summary}<ChangeList changes={a.changes} /></td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
    </AdminFrame>
  );
}
