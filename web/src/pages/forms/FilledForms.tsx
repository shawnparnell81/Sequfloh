import { useCallback, useEffect, useState } from "react";
import { Link, useNavigate } from "react-router-dom";
import { api } from "../../lib/api";
import { kindLabel, type FilledRow } from "../../lib/forms";
import { PrintButton } from "../../components/RecordBar";
import { fmtDate } from "../admin/AdminFrame";
import { FormsFrame } from "./FormsFrame";

/** The sections filled forms are kept in, by what their blank is for. */
/** Rows drawn at a time; Show more draws the next lot. Counts always cover every row. */
const PAGE = 500;
const SECTIONS: [string, string][] = [["", "All"], ["validation", "Validation"], ["development", "Development"], ["salt-spray", "Salt Spray Test Reports"], ["supplier", "Supplier Comparisons"]];

export function FilledForms() {
  const navigate = useNavigate();
  const [rows, setRows] = useState<FilledRow[] | null>(null);
  const [kind, setKind] = useState("");
  const [q, setQ] = useState("");
  const [error, setError] = useState("");
  const [shown, setShown] = useState(PAGE);
  const load = useCallback(() => api<FilledRow[]>(`/api/forms/filled?kind=${kind}&q=${encodeURIComponent(q)}`).then((r) => { setRows(r); setShown(PAGE); }).catch((e) => setError(e.message)), [kind, q]);
  useEffect(() => { const t = setTimeout(load, 150); return () => clearTimeout(t); }, [load]);
  return (
    <FormsFrame title="Filled Forms" kicker={rows ? `${rows.length.toLocaleString()} filled form${rows.length === 1 ? "" : "s"}` : undefined}>
      {error && <div className="error">{error}</div>}
      <div className="pm-tools no-print">
        <input type="search" className="pm-search" placeholder="Search reference, form or work order" value={q} onChange={(e) => setQ(e.target.value)} />
        <div className="chips-filter">{SECTIONS.map(([k, l]) => <button key={k} className={kind === k ? "on" : ""} onClick={() => setKind(k)}>{l}</button>)}</div>
        <span className="spacer" /><PrintButton />
      </div>
      {rows && rows.length > 0 && (
        <table className="grid-table">
          <thead><tr><th>Form</th><th>Reference</th><th>Work order</th><th>File</th><th>Last saved</th></tr></thead>
          <tbody>{rows.slice(0, shown).map((r) => (
            <tr key={r.id} onClick={() => navigate(`/forms/filled/${r.id}`)}>
              <td className="b"><Link to={`/forms/filled/${r.id}`}>{r.templateTitle}</Link> <span className="muted small">{kindLabel(r.templateKind)}</span></td>
              <td>{r.reference ?? <span className="muted">—</span>}</td>
              <td className="mono">{r.workOrderNumber ?? "—"}</td>
              <td className="mono small">{r.fileName} · v{r.version}</td>
              <td>{fmtDate(r.updatedAt)}{r.updatedByName && ` · ${r.updatedByName}`}</td>
            </tr>))}</tbody>
        </table>
      )}
      {rows && rows.length > shown && (
        <div className="no-print"><button className="btn" onClick={() => setShown(shown + PAGE)}>Show {Math.min(PAGE, rows.length - shown)} more</button> <span className="muted small">Showing {shown} of {rows.length}</span></div>
      )}
      {rows?.length === 0 && <div className="drop-empty"><b>No filled forms</b><span>Open a blank in the library and use Fill a new copy, or open a validation form on an FAI order.</span></div>}
    </FormsFrame>
  );
}
