import { useEffect, useState } from "react";
import { useParams } from "react-router-dom";
import { api } from "../../lib/api";
import type { Chargeback } from "../../lib/projects";
import { ChargebackDoc } from "../reports/ChargebackDoc";

/** Full-window paper view of a chargeback. Opens the print dialog, where "Save as PDF" makes the PDF. */
export function ChargebackPrint() {
  const { id } = useParams();
  const [r, setR] = useState<Chargeback | null>(null);
  const [error, setError] = useState("");
  useEffect(() => { api<Chargeback>(`/api/chargebacks/${id}`).then((x) => { setR(x); document.title = `Chargeback ${x.seq} - ${x.title}`; setTimeout(() => window.print(), 400); }).catch((e) => setError(e.message)); }, [id]);
  if (!r) return <div className="fv-msg">{error || "Opening…"}</div>;
  return (
    <div className="cb-print">
      <div className="cb-print-bar no-print"><b>Chargeback {r.seq}</b><span>Choose "Save as PDF" as the printer to make a PDF.</span><button className="btn primary" onClick={() => window.print()}>Print / Save as PDF</button><button className="btn ghost" onClick={() => window.close()}>Close</button></div>
      <div className="cb-paper"><ChargebackDoc r={r} /></div>
    </div>
  );
}
