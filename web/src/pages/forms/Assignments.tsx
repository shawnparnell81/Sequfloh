import { useCallback, useEffect, useState } from "react";
import { Link, Navigate, useNavigate, useParams } from "react-router-dom";
import { api } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import {
  ASSIGNMENT_FOLDERS, assignmentFolder, assignable, folderFormCount, formsInFolder, kindLabel, lineAssignmentsInFolder,
  type FormRow, type LineAssignments,
} from "../../lib/forms";
import { PrintButton } from "../../components/RecordBar";
import { FormsFrame } from "./FormsFrame";

/** Which forms belong to each product line, in Validation and Development folders. Only people make these; nothing is assigned automatically. FAI forms stay in Validation. */
export function Assignments() {
  const { folder: folderId } = useParams<{ folder?: string }>();
  const navigate = useNavigate();
  const folder = folderId ? assignmentFolder(folderId) : null;
  const { can } = useAuth();
  const assign = can("forms.assign");
  const [lines, setLines] = useState<LineAssignments[] | null>(null);
  const [forms, setForms] = useState<FormRow[]>([]);
  const [error, setError] = useState("");
  const load = useCallback(() => api<LineAssignments[]>("/api/forms/assignments").then(setLines).catch((e) => setError(e.message)), []);
  useEffect(() => { load(); api<FormRow[]>("/api/forms").then((r) => setForms(r.filter((f) => assignable(f.kind)))).catch(() => undefined); }, [load]);
  const act = async (fn: () => Promise<unknown>) => { try { await fn(); setError(""); await load(); } catch (e) { setError((e as Error).message); } };

  if (folderId && !folder) return <Navigate to="/forms/assign" replace />;

  const title = folder ? folder.label : "Product-line assignments";
  const kicker = folder ? "Product-line assignments" : "Validation and Development";
  const shown = folder && lines ? lineAssignmentsInFolder(lines, folder.id) : [];
  const blanks = folder ? formsInFolder(forms, folder.id) : [];

  return (
    <FormsFrame title={title} kicker={kicker}>
      {error && <div className="error" onClick={() => setError("")}>{error}</div>}
      <nav className="crumbs" aria-label="Folder path">
        <Link to="/forms/assign" className={!folder ? "here" : ""}>Product-line assignments</Link>
        {folder && <span><i>/</i><span className="here">{folder.label}</span></span>}
      </nav>
      {!folder && (
        <>
          <div className="list-tools no-print"><span className="count">Open a folder to see the forms assigned to each product line. Nothing is assigned automatically.</span><PrintButton /></div>
          <table className="grid-table">
            <thead><tr><th>Folder</th><th>Assigned forms</th></tr></thead>
            <tbody>
              {ASSIGNMENT_FOLDERS.map((f) => (
                <tr key={f.id} onClick={() => navigate(`/forms/assign/${f.id}`)}>
                  <td className="strong"><span className="fname"><span className="ftype folder">DIR</span><Link to={`/forms/assign/${f.id}`}>{f.label}</Link></span></td>
                  <td>{lines ? folderFormCount(lines, f.id) : "—"}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </>
      )}
      {folder && (
        <>
          <div className="list-tools no-print">
            <span className="count">{folder.id === "validation"
              ? "Assigned forms are listed first on FAI orders for parts in that line. FAI forms stay in this folder. Nothing is assigned or picked automatically."
              : "Assign development forms to each product line. Nothing is assigned automatically."}</span>
            <PrintButton />
          </div>
          {lines?.length === 0 && <div className="drop-empty"><b>No product lines yet</b><span>Add product lines in Engineering first.</span></div>}
          {blanks.length === 0 && lines && lines.length > 0 && (
            <div className="note-box">No {folder.id === "validation" ? "validation or FAI" : "development"} blanks in the library yet. <Link to="/forms">Add one</Link>, then assign it here.</div>
          )}
          <div className="assign-board">
            {shown.map((l) => {
              const have = new Set(l.forms.map((f) => f.id));
              const left = blanks.filter((f) => !have.has(f.id));
              return (
                <section key={l.lineId} className={`assign-line${l.forms.length === 0 ? " none" : ""}`}>
                  <header><h2>{l.lineName}</h2>{l.isHidden && <span className="muted small">hidden line</span>}<span className="assign-count">{l.forms.length}</span></header>
                  <div className="assign-forms">
                    {l.forms.length === 0 && <span className="muted">No forms assigned.</span>}
                    {l.forms.map((f) => (
                      <span key={f.id} className={`assign-chip k-${f.kind}${f.isRetired ? " retired" : ""}`} title={f.assignedByName ? `Assigned by ${f.assignedByName}` : undefined}>
                        <em>{kindLabel(f.kind)}</em><Link to={`/forms/${f.id}`}>{f.title}</Link>
                        {assign && <button aria-label={`Remove ${f.title} from ${l.lineName}`} onClick={() => act(() => api(`/api/forms/assignments/${l.lineId}/${f.id}`, { method: "DELETE" }))}>×</button>}
                      </span>))}
                  </div>
                  {assign && left.length > 0 && (
                    <select className="assign-add no-print" value="" onChange={(e) => e.target.value && act(() => api("/api/forms/assignments", { method: "POST", body: { productLineId: l.lineId, templateId: e.target.value } }))}>
                      <option value="">+ Assign a form…</option>
                      {left.map((f) => <option key={f.id} value={f.id}>{kindLabel(f.kind)} · {f.title}</option>)}
                    </select>
                  )}
                </section>
              );
            })}
          </div>
        </>
      )}
    </FormsFrame>
  );
}
