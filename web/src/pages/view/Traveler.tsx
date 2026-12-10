import { useEffect, useState, Fragment } from "react";
import { useParams, useSearchParams } from "react-router-dom";
import { api } from "../../lib/api";
import type { WoDetail } from "../../lib/wo";
import { Barcode } from "../../components/Barcode";
import { fmtDate } from "../admin/AdminFrame";
import { QrCode } from "../../components/QrCode";
import { useControlledCopy } from "../../lib/printStamp";

/** The paper traveler that rides with the job. Scanning its barcode into the search bar opens the order. */
export function Traveler() {
  const { id } = useParams();
  const [w, setW] = useState<WoDetail | null>(null);
  useControlledCopy();
  const [error, setError] = useState("");
  useEffect(() => { api<WoDetail>(`/api/wo/${id}`).then((d) => { setW(d); document.title = `${d.number} traveler`; }).catch((e) => setError(e.message)); }, [id]);
  if (error) return <div className="fv-msg error">{error}</div>;
  if (!w) return <div className="fv-msg">Loading…</div>;
  return (
    <div className="traveler-page">
      <div className="trav-tools no-print"><button className="btn primary" onClick={() => window.print()}>Print</button><button className="btn ghost" onClick={() => window.close()}>Close</button></div>
      <TravelerDoc w={w} />
    </div>
  );
}

/** Several travelers in one print job, one per page, for the orders picked on the Work Orders list. */
export function Travelers() {
  const [params] = useSearchParams();
  const ids = (params.get("ids") ?? "").split(",").filter(Boolean);
  const [list, setList] = useState<WoDetail[] | null>(null);
  useControlledCopy();
  const [error, setError] = useState("");
  const key = ids.join(",");
  useEffect(() => {
    document.title = `${ids.length} travelers`;
    Promise.all(ids.map((i) => api<WoDetail>(`/api/wo/${i}`))).then(setList).catch((e) => setError(e.message));
  }, [key]);
  if (error) return <div className="fv-msg error">{error}</div>;
  if (!list) return <div className="fv-msg">Loading…</div>;
  return (
    <div className="traveler-page">
      <div className="trav-tools no-print"><button className="btn primary" onClick={() => window.print()}>Print {list.length} travelers</button><button className="btn ghost" onClick={() => window.close()}>Close</button></div>
      {list.map((w) => <TravelerDoc key={w.id} w={w} />)}
    </div>
  );
}

function TravelerDoc({ w }: { w: WoDetail }) {
  return (
  <article className={`traveler c-${w.typeColor}`}>
    <header>
      <div><div className="trav-type">{w.typeName}</div><h1 className="mono">{w.number}</h1><p>{w.title}</p></div>
      <div className="trav-codes">
        <Barcode value={w.number} height={64} />
        <figure className="trav-qr"><QrCode value={`${window.location.origin}/work-orders/${w.id}`} size={84} label={`QR code: open ${w.number}`} /><figcaption>Scan for live record</figcaption></figure>
      </div>
    </header>
    <dl className="trav-grid">
      <dt>Part</dt><dd className="mono">{w.partNumber ?? "—"}</dd>
      <dt>Description</dt><dd>{w.partDescription ?? "—"}</dd>
      <dt>Customer</dt><dd>{w.customer ?? "—"}</dd>
      <dt>Quantity</dt><dd>{w.quantity ?? "—"}</dd>
      {w.siteName && <><dt>Site</dt><dd>{w.siteName}</dd></>}
      <dt>Created</dt><dd>{fmtDate(w.createdAt)}{w.createdByName && ` · ${w.createdByName}`}</dd>
      <dt>Status</dt><dd>{w.status}</dd>
      {(w.drawings?.length ? w.drawings : w.drawing ? [w.drawing] : []).map((d) => (
        <Fragment key={d.id}><dt>Drawing</dt><dd className="mono">{d.number} rev {d.revision ?? "—"}{d.folderPath ? ` · ${d.folderPath}` : ""}</dd></Fragment>
      ))}
      {w.workInstruction && <><dt>Work instruction</dt><dd className="mono">{w.workInstruction.number} rev {w.workInstruction.revision}</dd></>}
      {w.validationForm && <><dt>Validation form</dt><dd>{w.validationForm.name}</dd></>}
      {w.faiResult && <><dt>FAI result</dt><dd>{w.faiResult}{w.faiDisposition && w.faiDisposition !== w.faiResult && ` · ${w.faiDisposition}`}{w.faiConcessionReason && ` (${w.faiConcessionReason})`}{w.faiResultByName && ` · ${w.faiResultByName}`}{w.faiResultAt && ` · ${fmtDate(w.faiResultAt)}`}{w.faiResultNote && ` · ${w.faiResultNote}`}</dd></>}
      {w.faiDecidedByName && <><dt>FAI decision</dt><dd>{w.faiDisposition} · {w.faiDecidedByName}{w.faiDecidedAt && ` · ${fmtDate(w.faiDecidedAt)}`} · {w.faiDecisionNote}</dd></>}
      <dt>Sign-off</dt><dd>{w.signedOffByName ? (w.signOffRequired ? `Signed by ${w.signedOffByName}` : `Completed by ${w.signedOffByName}`) : w.signOffRequired ? "Required" : "By the person who closes the order"}</dd>
    </dl>
    {w.notes && <section><h2>Notes</h2><p className="pre">{w.notes}</p></section>}
    <section><h2>Work completed</h2><p className="pre">{w.workCompleted || "—"}</p></section>
    <section><h2>Findings</h2><p className="pre">{w.findings || "—"}</p></section>
    {w.kind === "repair" && w.parts.length > 0 && (
      <section><h2>Parts list</h2>
        <table><thead><tr><th>#</th><th>Part number</th><th>Description</th><th>Qty</th><th>Notes</th></tr></thead>
          <tbody>{w.parts.map((p, i) => <tr key={i}><td>{i + 1}</td><td className="mono">{p.partNumber}</td><td>{p.description}</td><td>{p.quantity}</td><td>{p.notes}</td></tr>)}</tbody></table>
      </section>
    )}
    <section><h2>Work log</h2>
      <table className="log"><thead><tr><th>Name</th><th>Date</th><th>Start</th><th>Stop</th><th>Notes</th></tr></thead>
        <tbody>{Array.from({ length: 6 }, (_, i) => <tr key={i}><td /><td /><td /><td /><td /></tr>)}</tbody></table>
    </section>
    <footer><span>Closed by ______________________</span><span>Date __________</span></footer>
  </article>
  );
}
