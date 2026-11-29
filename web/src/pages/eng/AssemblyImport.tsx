import { useEffect, useState } from "react";
import { upload } from "../../lib/api";
import { Modal } from "../../components/Modal";
import { assemblyFields } from "../../lib/eng";

type Row = { row: number; partId: string; partNumber: string; outcome: "add" | "update" | "same" | "skip" | "invalid"; message: string; upc: string | null; values: Record<string, string | null> };
type Result = { saved: boolean; changed: number; same: number; rowsWithoutPart: number; upcFilled: number; upcDiffers: number; missing: string[]; rows: Row[] };
const label = { add: "Add", update: "Replace", same: "No change", skip: "Skip", invalid: "Not usable" } as const;

/** Preview the CSA assemblies workbook against parts already in a line, then save. Never adds parts or links drawings. */
export function AssemblyImport({ file, lineId, lineName, onClose, onSaved }: { file: File; lineId: string; lineName: string; onClose: () => void; onSaved: () => void }) {
  const [res, setRes] = useState<Result | null>(null);
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  const send = async (confirm: boolean) => {
    setBusy(true);
    try {
      const form = new FormData();
      form.append("file", file); form.append("lineId", lineId); form.append("confirm", confirm ? "true" : "false");
      const r = await upload<Result>("/api/eng/assemblies/import", form);
      setRes({ ...r, saved: confirm });
      if (confirm) onSaved();
    } catch (e) { setError((e as Error).message); }
    setBusy(false);
  };
  useEffect(() => { send(false); }, []);

  return (
    <Modal title={res?.saved ? `Saved components for ${res.changed} parts in ${lineName}` : `Assembly components from ${file.name} for ${lineName}`} onClose={onClose} wide
      actions={res && !res.saved && <button className="rb primary" disabled={busy || res.changed === 0} onClick={() => send(true)}>{busy ? "Saving…" : `Save ${res.changed} ${res.changed === 1 ? "part" : "parts"}`}</button>}>
      {error && <div className="error">{error}</div>}
      {busy && !res && <div className="busy">Reading the file…</div>}
      {res && (
        <>
          <div className="tally">
            <span className="t-ok"><b>{res.changed}</b> {res.saved ? "saved" : "to save"}</span>
            <span className="t-warn"><b>{res.same}</b> no change</span>
            <span className="t-ok"><b>{res.upcFilled}</b> blank part UPCs {res.saved ? "filled" : "to fill"}</span>
            {res.upcDiffers > 0 && <span className="t-warn"><b>{res.upcDiffers}</b> UPCs differ (left as they are)</span>}
            <span className="t-bad"><b>{res.rowsWithoutPart}</b> rows with no matching part in {lineName}</span>
          </div>
          <p className="muted">Rows match parts already in {lineName} by OREILLY PN or SENSEN #. No parts are added and no drawings are linked. A row replaces that part's components as written; blanks stay blank. UPC CODE fills the part's own UPC only where it is blank.
            {res.missing.length > 0 && <b className="flag"> Columns not in the file: {res.missing.join(", ")}.</b>}</p>
          <div className="sheet-scroll short">
            <table className="sheet">
              <thead><tr><th>Row</th><th>Result</th><th>Part</th>{assemblyFields.map(([k, l]) => <th key={k}>{l}</th>)}<th>UPC</th><th>Note</th></tr></thead>
              <tbody>
                {res.rows.map((r) => (
                  <tr key={`${r.row}-${r.partId}`} className={`o-${r.outcome === "update" ? "add" : r.outcome === "same" ? "skip" : r.outcome}`}>
                    <th>{r.row}</th><td><span className="otag">{label[r.outcome]}</span></td><td>{r.partNumber}</td>
                    {assemblyFields.map(([k]) => <td key={k}>{r.values[k] ?? ""}</td>)}<td>{r.upc ?? ""}</td><td className="note">{r.message}</td>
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
