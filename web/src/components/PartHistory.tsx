import { useEffect, useState } from "react";
import { Link } from "react-router-dom";
import { api } from "../lib/api";
import { fmtDate } from "../pages/admin/AdminFrame";

type Ncr = { id: string; number: string; found: string | null; repairable: string | null; disposition: string | null; status: string; workOrderNumber: string | null; createdAt: string };
type Insp = { id: string; number: string; status: string; inspectionType: string | null; inspectionResult: string | null; defectsFound: number | null; reason: string | null; createdAt: string };
type Fai = { id: string; number: string; status: string; faiResult: string; faiDisposition: string | null; faiResultNote: string | null; faiResultAt: string | null };
export type PartHistoryData = { ncrs: Ncr[] | null; ncrTotal: number; inspections: Insp[] | null; inspectionTotal: number; fai: Fai[] | null; faiTotal: number };

const tone = (r: string | null | undefined) => (r && /fail|reject/i.test(r) ? " bad" : r && /pass|accept/i.test(r) ? " good" : "");

/** Past NCRs, inspections and FAI results for a part. In a form (newTab) links open in a new tab so the draft isn't lost. */
export function PartHistory({ partId, newTab = false, compact = false }: { partId: string; newTab?: boolean; compact?: boolean }) {
  const [h, setH] = useState<PartHistoryData | null>(null);
  useEffect(() => {
    let live = true;
    setH(null);
    api<PartHistoryData>(`/api/parts/${partId}/history`).then((r) => { if (live) setH(r); }).catch(() => undefined);
    return () => { live = false; };
  }, [partId]);
  if (!h) return null;
  const total = h.ncrTotal + h.inspectionTotal + h.faiTotal;
  if (total === 0) return compact ? null : <div className="part-history empty muted">No past NCRs, inspections or FAI results for this part.</div>;
  const go = (to: string, text: string) => <Link to={to} className="mono" {...(newTab ? { target: "_blank", rel: "noopener" } : {})}>{text}</Link>;
  const more = (shown: number, all: number) => all > shown ? <li className="muted">and {all - shown} older</li> : null;
  return (
    <div className={`part-history${compact ? " compact" : ""}`}>
      {compact && <div className="ph-head">Past issues for this part · {total}</div>}
      {h.ncrs && h.ncrs.length > 0 && <div className="ph-group"><b>NCRs · {h.ncrTotal}</b><ul>
        {h.ncrs.map((n) => <li key={n.id}>{go(`/m/ncr/${n.id}`, n.number)} <span className="muted">{fmtDate(n.createdAt)}</span> {n.disposition ?? n.repairable ?? "No decision yet"}{n.found && <small> · {n.found}</small>}</li>)}
        {more(h.ncrs.length, h.ncrTotal)}</ul></div>}
      {h.inspections && h.inspections.length > 0 && <div className="ph-group"><b>Inspections · {h.inspectionTotal}</b><ul>
        {h.inspections.map((r) => <li key={r.id}>{go(`/inspections/${r.id}`, r.number)} <span className="muted">{fmtDate(r.createdAt)}</span> <span className={`ph-res${tone(r.inspectionResult)}`}>{r.inspectionResult ?? r.status}</span>
          {r.defectsFound ? <small> · {r.defectsFound} defects</small> : null}{r.reason && <small> · {r.reason}</small>}</li>)}
        {more(h.inspections.length, h.inspectionTotal)}</ul></div>}
      {h.fai && h.fai.length > 0 && <div className="ph-group"><b>FAI results · {h.faiTotal}</b><ul>
        {h.fai.map((w) => <li key={w.id}>{go(`/work-orders/${w.id}`, w.number)} {w.faiResultAt && <span className="muted">{fmtDate(w.faiResultAt)}</span>} <span className={`ph-res${tone(w.faiResult)}`}>{w.faiResult}</span>
          {w.faiDisposition && <small> · {w.faiDisposition}</small>}{w.faiResultNote && <small> · {w.faiResultNote}</small>}</li>)}
        {more(h.fai.length, h.faiTotal)}</ul></div>}
    </div>
  );
}
