import { useCallback, useEffect, useState } from "react";
import { Link, useNavigate } from "react-router-dom";
import { api } from "../../lib/api";
import { fmtDateTime } from "../../lib/dates";
import { statusTone, type EntryRow } from "../../lib/builtForms";
import { FormsFrame } from "./FormsFrame";
import { PrintButton } from "../../components/RecordBar";

/** Every record filled from a built form, newest first. */
export function BuiltRecords() {
  const navigate = useNavigate();
  const [rows, setRows] = useState<EntryRow[] | null>(null);
  const [q, setQ] = useState("");
  const [status, setStatus] = useState("");
  const [error, setError] = useState("");
  const load = useCallback(() => api<EntryRow[]>(`/api/forms/built/entries?q=${encodeURIComponent(q)}&status=${encodeURIComponent(status)}`).then(setRows).catch((e) => setError(e.message)), [q, status]);
  useEffect(() => { const t = setTimeout(load, 150); return () => clearTimeout(t); }, [load]);
  return (
    <FormsFrame title="Records" kicker={`${rows?.length ?? 0} record${rows?.length === 1 ? "" : "s"} from built forms`}>
      {error && <div className="error">{error}</div>}
      <div className="pm-tools no-print">
        <input type="search" className="pm-search narrow" placeholder="Search record number or reference" value={q} onChange={(e) => setQ(e.target.value)} />
        <div className="chips-filter">{["", "Draft", "Submitted", "Signed off"].map((s) => <button key={s} className={status === s ? "on" : ""} onClick={() => setStatus(s)}>{s || "All"}</button>)}</div>
        <span className="spacer" /><PrintButton />
      </div>
      {rows && rows.length === 0 ? <div className="drop-empty"><b>No records yet</b><span>Open a released built form and fill a new record.</span></div> : rows && (
        <table className="grid-table">
          <thead><tr><th>Record</th><th>Form</th><th>Rev</th><th>Reference</th><th>Status</th><th>Work order</th><th>Part</th><th>Last saved</th></tr></thead>
          <tbody>{rows.map((r) => (
            <tr key={r.id} onClick={() => navigate(`/forms/records/${r.id}`)}>
              <td className="mono b"><Link to={`/forms/records/${r.id}`}>{r.recordNo}</Link></td>
              <td><span className="mono">{r.documentId}</span> {r.title}</td><td className="mono">{r.rev}</td><td>{r.reference ?? "—"}</td>
              <td><span className={`tag t-${statusTone(r.status)}`}>{r.status}</span></td>
              <td className="mono">{r.workOrder ?? "—"}</td><td className="mono">{r.part ?? "—"}</td>
              <td>{fmtDateTime(r.updatedAt)}{r.updatedByName && ` · ${r.updatedByName}`}</td>
            </tr>))}</tbody>
        </table>
      )}
    </FormsFrame>
  );
}
