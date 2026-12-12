import { useCallback, useEffect, useState } from "react";
import { Link, useNavigate, useSearchParams } from "react-router-dom";
import { api } from "../../lib/api";
import { FILLED_KIND_FOLDERS, TEST_DATA_ROOT, filledAtFolder, kindLabel, type FilledRow } from "../../lib/forms";
import { useAuth } from "../../lib/auth";
import { COMPLETED_FORM_TYPES, ImportButtons, MB, sendFile } from "../../lib/imports";
import { PrintButton } from "../../components/RecordBar";
import { fmtDate } from "../admin/AdminFrame";
import { FormsFrame } from "./FormsFrame";

/** The sections filled forms are kept in, by what their blank is for. */
/** Rows drawn at a time; Show more draws the next lot. Counts always cover every row. */
const PAGE = 500;
const SECTIONS: [string, string][] = [["", "All"], ["validation", "Validation"], ["development", "Development"], ["salt-spray", "Salt Spray Test Reports"], ["supplier", "Supplier Comparisons"]];

export function FilledForms() {
  const navigate = useNavigate();
  const { can } = useAuth();
  const [rows, setRows] = useState<FilledRow[] | null>(null);
  const [params, setParams] = useSearchParams();
  const rawKind = params.get("kind") ?? "";
  const kind = SECTIONS.some(([k]) => k === rawKind) ? rawKind : "";
  const setKind = (k: string) => {
    const next = new URLSearchParams(params);
    if (k) next.set("kind", k); else next.delete("kind");
    setParams(next, { replace: true });
  };
  const [folder, setFolder] = useState<string[]>([]);
  const [q, setQ] = useState("");
  const [error, setError] = useState("");
  const [shown, setShown] = useState(PAGE);
  const load = useCallback(() => api<FilledRow[]>(`/api/forms/filled?kind=${kind}&q=${encodeURIComponent(q)}`).then((r) => { setRows(r); setShown(PAGE); }).catch((e) => setError(e.message)), [kind, q]);
  useEffect(() => { const t = setTimeout(load, 150); return () => clearTimeout(t); }, [load]);
  const searching = q.trim().length > 0;
  const browse = rows && !searching ? filledAtFolder(rows, kind, folder) : null;
  const forms = searching ? (rows ?? []) : (browse?.forms ?? []);
  const open = (path: string[]) => { setFolder(path); setShown(PAGE); };
  const kindName = SECTIONS.find(([k]) => k === kind)?.[1] ?? "All";
  return (
    <FormsFrame title="Filled Forms" kicker={rows ? `${rows.length.toLocaleString()} filled form${rows.length === 1 ? "" : "s"}` : undefined}>
      {error && <div className="error">{error}</div>}
      <div className="pm-tools no-print">
        <input type="search" className="pm-search" placeholder="Search reference, form or work order" value={q} onChange={(e) => setQ(e.target.value)} />
        <div className="chips-filter">{SECTIONS.map(([k, l]) => <button key={k} className={kind === k ? "on" : ""} onClick={() => { setKind(k); setFolder([]); }}>{l}</button>)}</div>
        <span className="spacer" />{kind && can("forms.fill") && <ImportButtons accept={COMPLETED_FORM_TYPES} maxBytes={20 * MB} what="completed form" onDone={load}
          note={`Saved straight into ${kindName} as completed forms. A whole folder keeps its folders here, the same as Test Data Projects.`}
          send={(file, path) => { const dirs = path.split("/").slice(0, -1); return sendFile("/api/forms/filled/import", { kind, folder: dirs.length ? [TEST_DATA_ROOT, FILLED_KIND_FOLDERS[kind], ...folder, ...dirs].join(" / ") : folder.length ? [TEST_DATA_ROOT, FILLED_KIND_FOLDERS[kind], ...folder].join(" / ") : "" })(file); }} />}<PrintButton />
      </div>
      {!searching && rows && rows.length > 0 && (
        <nav className="crumbs" aria-label="Folder path">
          <button type="button" className={folder.length === 0 ? "here" : ""} onClick={() => open([])}>{kind ? kindName : "All filled forms"}</button>
          {folder.map((name, i) => (
            <span key={folder.slice(0, i + 1).join(" / ")}>
              <i>/</i>
              <button type="button" onClick={() => open(folder.slice(0, i + 1))}>{name}</button>
            </span>
          ))}
        </nav>
      )}
      {rows && (forms.length > 0 || (browse && browse.folders.length > 0)) && (
        <table className="grid-table">
          <thead><tr><th>Form</th><th>Reference</th><th>Work order</th><th>File</th><th>Last saved</th></tr></thead>
          <tbody>
            {browse?.folders.map((f) => (
              <tr key={`folder:${f.name}`} onClick={() => open([...folder, f.name])}>
                <td className="strong"><span className="fname"><span className="ftype folder">DIR</span>{f.name}</span></td>
                <td><span className="muted">—</span></td>
                <td className="mono">—</td>
                <td className="mono small">{f.count.toLocaleString()} form{f.count === 1 ? "" : "s"}</td>
                <td />
              </tr>
            ))}
            {forms.slice(0, shown).map((r) => (
              <tr key={r.id} onClick={() => navigate(`/forms/filled/${r.id}`)}>
                <td className="b"><Link to={`/forms/filled/${r.id}`}>{r.templateTitle}</Link> <span className="muted small">{kindLabel(r.templateKind)}</span></td>
                <td>{r.reference ?? <span className="muted">—</span>}</td>
                <td className="mono">{r.workOrderNumber ?? "—"}</td>
                <td className="mono small">{r.fileName} · v{r.version}</td>
                <td>{fmtDate(r.updatedAt)}{r.updatedByName && ` · ${r.updatedByName}`}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
      {forms.length > shown && (
        <div className="no-print"><button className="btn" onClick={() => setShown(shown + PAGE)}>Show {Math.min(PAGE, forms.length - shown)} more</button> <span className="muted small">Showing {shown} of {forms.length}</span></div>
      )}
      {rows?.length === 0 && <div className="drop-empty"><b>No filled forms</b><span>Open a blank in the library and use Fill a new copy, or open a validation form on an FAI order.</span></div>}
      {rows && rows.length > 0 && forms.length === 0 && (!browse || browse.folders.length === 0) && (
        <div className="drop-empty"><b>No filled forms in this folder</b></div>
      )}
    </FormsFrame>
  );
}
