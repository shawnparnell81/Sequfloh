import { useEffect, useState } from "react";
import { useParams } from "react-router-dom";
import { api } from "../../lib/api";
import type { Report } from "../../lib/reports";
import { ReportDoc } from "../reports/ReportDoc";

/** Full-window paper view of a monthly, time or work order report. Opens the print dialog, where "Save as PDF" makes the PDF. */
export function ReportPrint() {
  const { id } = useParams();
  const [r, setR] = useState<Report | null>(null);
  const [error, setError] = useState("");
  useEffect(() => { api<Report>(`/api/reports/${id}`).then((x) => { setR(x); document.title = `${x.kindLabel} ${x.seq} - ${x.title}`; setTimeout(() => window.print(), 400); }).catch((e) => setError(e.message)); }, [id]);
  if (!r) return <div className="fv-msg">{error || "Opening…"}</div>;
  return (
    <div className="cb-print">
      <div className="cb-print-bar no-print"><b>{r.kindLabel} {r.seq}</b><span>Choose "Save as PDF" as the printer to make a PDF.</span><button className="btn primary" onClick={() => window.print()}>Print / Save as PDF</button><button className="btn ghost" onClick={() => window.close()}>Close</button></div>
      <div className="cb-paper wide"><ReportDoc r={r} /></div>
    </div>
  );
}
