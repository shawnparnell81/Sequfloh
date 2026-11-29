import { useEffect, useState } from "react";
import { upload } from "../../lib/api";
import { Modal } from "../../components/Modal";

type Row = { row: number; partNumber: string; description: string; drawingNumber: string; customer: string; outcome: "add" | "skip" | "invalid"; message: string };
type Result = { saved: boolean; added: number; headers: Record<string, string>; missing: string[]; rows: Row[] };

/** Preview a parts file, then import. Importing never links drawings; that's the Link drawings button. */
export function PartsImport({ file, lineId, lineName, onClose, onSaved }: { file: File; lineId: string; lineName: string; onClose: () => void; onSaved: () => void }) {
  const [res, setRes] = useState<Result | null>(null);
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  const send = async (confirm: boolean) => {
    setBusy(true);
    try {
      const form = new FormData();
      form.append("file", file); form.append("lineId", lineId); form.append("confirm", confirm ? "true" : "false");
      const r = await upload<Result>("/api/eng/parts/import", form);
      setRes(r);
      if (confirm) onSaved();
    } catch (e) { setError((e as Error).message); }
    setBusy(false);
  };
  useEffect(() => { send(false); }, []);

  const adds = res?.rows.filter((r) => r.outcome === "add").length ?? 0;
  return (
    <Modal title={res?.saved ? `Imported ${res.added} parts into ${lineName}` : `Import ${file.name} into ${lineName}`} onClose={onClose} wide
      actions={res && !res.saved && <button className="rb primary" disabled={busy || adds === 0} onClick={() => send(true)}>{busy ? "Importing…" : `Import ${adds} ${adds === 1 ? "part" : "parts"}`}</button>}>
      {error && <div className="error">{error}</div>}
      {busy && !res && <div className="busy">Reading the file…</div>}
      {res && (
        <>
          <div className="tally">
            <span className="t-ok"><b>{adds}</b> {res.saved ? "added" : "to add"}</span>
            <span className="t-warn"><b>{res.rows.filter((r) => r.outcome === "skip").length}</b> skipped</span>
            <span className="t-bad"><b>{res.rows.filter((r) => r.outcome === "invalid").length}</b> not usable</span>
          </div>
          <p className="muted">Columns found: {Object.entries(res.headers).map(([k, v]) => <span key={k} className="chip">{v}</span>)}
            {res.missing.includes("Drawing number") && <b className="flag"> No Drawing number column, so Link drawings will have nothing to match for these parts.</b>}
          </p>
          <p className="muted">Values are saved exactly as written. Existing parts are never overwritten. No drawings are linked by importing.</p>
          <div className="sheet-scroll short">
            <table className="sheet">
              <thead><tr><th>Row</th><th>Result</th><th>Part number</th><th>Description</th><th>Drawing number</th><th>Customer</th><th>Note</th></tr></thead>
              <tbody>
                {res.rows.map((r) => (
                  <tr key={r.row} className={`o-${r.outcome}`}>
                    <th>{r.row}</th><td><span className={`otag o-${r.outcome}`}>{r.outcome === "add" ? (res.saved ? "Added" : "Add") : r.outcome === "skip" ? "Skip" : "Not usable"}</span></td>
                    <td>{r.partNumber}</td><td>{r.description}</td><td>{r.drawingNumber}</td><td>{r.customer}</td><td className="note">{r.message}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </>
      )}
    </Modal>
  );
}
