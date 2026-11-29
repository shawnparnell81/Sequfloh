import { useCallback, useEffect, useState } from "react";
import { Link } from "react-router-dom";
import { api } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import { assignable, kindLabel, type FormRow, type LineAssignments } from "../../lib/forms";
import { PrintButton } from "../../components/RecordBar";
import { FormsFrame } from "./FormsFrame";

/** Which validation and FAI forms belong to each product line. Only people make these; nothing is assigned automatically. */
export function Assignments() {
  const { can } = useAuth();
  const assign = can("forms.assign");
  const [lines, setLines] = useState<LineAssignments[] | null>(null);
  const [forms, setForms] = useState<FormRow[]>([]);
  const [error, setError] = useState("");
  const load = useCallback(() => api<LineAssignments[]>("/api/forms/assignments").then(setLines).catch((e) => setError(e.message)), []);
  useEffect(() => { load(); api<FormRow[]>("/api/forms").then((r) => setForms(r.filter((f) => assignable(f.kind)))).catch(() => undefined); }, [load]);
  const act = async (fn: () => Promise<unknown>) => { try { await fn(); setError(""); await load(); } catch (e) { setError((e as Error).message); } };

  return (
    <FormsFrame title="Form Assignments" kicker="Validation & FAI per product line">
      {error && <div className="error" onClick={() => setError("")}>{error}</div>}
      <div className="list-tools no-print"><span className="count">Assigned forms are listed first on FAI orders for parts in that line. Nothing is assigned or picked automatically.</span><PrintButton /></div>
      {lines?.length === 0 && <div className="drop-empty"><b>No product lines yet</b><span>Add product lines in Engineering first.</span></div>}
      {forms.length === 0 && lines && lines.length > 0 && <div className="note-box">No validation or FAI blanks in the library yet. <Link to="/forms">Add one</Link>, then assign it here.</div>}
      <div className="assign-board">
        {lines?.map((l) => {
          const have = new Set(l.forms.map((f) => f.id));
          const left = forms.filter((f) => !have.has(f.id));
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
    </FormsFrame>
  );
}
