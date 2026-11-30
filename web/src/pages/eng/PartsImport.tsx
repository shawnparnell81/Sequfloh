import { useEffect, useState } from "react";
import { api, ApiError, upload } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import { Modal } from "../../components/Modal";
import type { BrandRec, CustomerRec } from "../../lib/eng";

type Row = { tab: string | null; line: string; row: number; partNumber: string; description: string; drawingNumber: string; upc: string; customer: string; outcome: "add" | "skip" | "customer" | "invalid"; message: string; customers?: string[]; brands?: string[] };
type Tab = { tab: string; line: string | null; isNew: boolean; skipped: string | null; add?: number; skip?: number; invalid?: number; headers?: Record<string, string>; missing?: string[]; unused?: string[] };
type Result = { saved: boolean; added: number; customerAdds?: number; newCustomers?: string[]; brandTags?: { brand: string; parts: number }[]; newBrands?: string[];
  customerTags?: { customer: string; parts: number }[]; customersNotOnList?: { name: string; fields: string[]; labels: string[]; parts: number }[]; headers: Record<string, string> | null; missing: string[] | null; unused: string[] | null; allTabs: boolean; tabs: Tab[]; newLines: string[]; rows: Row[] };

/** How many rows the preview lists; every row that won't be added is always listed. */
const SHOW_ADDS = 300;

/**
 * Preview a parts file, then import. One line: the file goes into the line picked. Every tab: each tab of the workbook goes into the product line
 * with the same name, as QualGuard IQ did. Importing never links drawings; that's the Link drawings button.
 */
export function PartsImport({ file, lineId, lineName, customers = [], startCustomerId = "", brands = [], startBrandId = "", onClose, onSaved }: { file: File; lineId: string | null; lineName: string | null; customers?: CustomerRec[]; startCustomerId?: string; brands?: BrandRec[]; startBrandId?: string; onClose: () => void; onSaved: () => void }) {
  // the customer this file is for: every part in it is tagged to that customer; a part already in the Part Master gets the customer added
  const [customerId, setCustomerId] = useState(startCustomerId);
  // the brand this file is for, the same way: every part in it goes under that brand
  const [brandId, setBrandId] = useState(startBrandId);
  const { can } = useAuth();
  const workbook = /\.xls[xm]$/i.test(file.name);
  const [allTabs, setAllTabs] = useState(!lineId);
  const [addLines, setAddLines] = useState(can("lines.manage"));
  const [res, setRes] = useState<Result | null>(null);
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  const send = async (confirm: boolean) => {
    setBusy(true); setError("");
    try {
      const form = new FormData();
      form.append("file", file); form.append("confirm", confirm ? "true" : "false");
      if (lineId) form.append("lineId", lineId);
      if (customerId) form.append("customerId", customerId);
      if (brandId) form.append("brandId", brandId);
      form.append("allTabs", allTabs ? "true" : "false"); form.append("addLines", allTabs && addLines ? "true" : "false");
      const r = await upload<Result>("/api/eng/parts/import", form);
      setRes(r);
      if (confirm) onSaved();
    } catch (e) {
      // a refused workbook still lists why each tab couldn't be used
      const tabs = (e instanceof ApiError ? (e.data as { tabs?: Tab[] } | undefined)?.tabs : undefined);
      setRes(tabs?.length ? { saved: false, added: 0, headers: null, missing: null, unused: null, allTabs: true, tabs, newLines: [], rows: [] } : null);
      setError((e as Error).message);
    }
    setBusy(false);
  };
  useEffect(() => { send(false); }, [allTabs, addLines, customerId, brandId]);

  const adds = res?.rows.filter((r) => r.outcome === "add").length ?? 0;
  const tags = res?.rows.filter((r) => r.outcome === "customer").length ?? 0;
  let shownAdds = 0;
  const shown = res?.rows.filter((r) => r.outcome !== "add" || shownAdds++ < SHOW_ADDS) ?? [];
  const where = allTabs ? "the product lines named after each tab" : lineName;
  return (
    <Modal title={res?.saved ? `Imported ${res.added} parts` : `Import ${file.name}`} onClose={onClose} wide
      actions={res && !res.saved && <button className="rb primary" disabled={busy || adds + tags === 0} onClick={() => send(true)}>{busy ? "Importing…" : `Import ${adds} ${adds === 1 ? "part" : "parts"}${tags ? ` · add customer or brand to ${tags} existing` : ""}`}</button>}>
      {error && <div className="error">{error}</div>}
      {!res?.saved && (
        <div className="fields row">
          {workbook && lineId && (
            <label className="check"><input type="checkbox" checked={allTabs} disabled={busy} onChange={(e) => setAllTabs(e.target.checked)} />
              Import every tab <small>each tab goes into the product line with the same name</small></label>
          )}
          {!allTabs && <p className="muted">Into <b>{lineName}</b>. Only the first sheet is read.</p>}
          <label>Customer <small>every part in this file is for this customer</small><select value={customerId} disabled={busy} onChange={(e) => setCustomerId(e.target.value)}>
            <option value="">None (or the file's Customer column)</option>
            {customers.filter((c) => !c.isHidden || c.id === customerId).map((c) => <option key={c.id} value={c.id}>{c.name}</option>)}
          </select></label>
          <label>Brand <small>every part in this file goes under this brand</small><select value={brandId} disabled={busy} onChange={(e) => setBrandId(e.target.value)}>
            <option value="">None (or the file's Brand column)</option>
            {brands.filter((b) => !b.isHidden || b.id === brandId).map((b) => <option key={b.id} value={b.id}>{b.name}</option>)}
          </select></label>
          {allTabs && can("lines.manage") && (
            <label className="check"><input type="checkbox" checked={addLines} disabled={busy} onChange={(e) => setAddLines(e.target.checked)} />
              Add the missing product lines <small>a tab with no line of its name becomes a new line, named exactly as the tab</small></label>
          )}
        </div>
      )}
      {busy && !res && <div className="busy">Reading the file…</div>}
      {res && (
        <>
          <div className="tally">
            <span className="t-ok"><b>{adds}</b> {res.saved ? "added" : "to add"}</span>
            <span className="t-warn"><b>{res.rows.filter((r) => r.outcome === "skip").length}</b> skipped</span>
            {tags > 0 && <span className="t-ok"><b>{tags}</b> existing {tags === 1 ? "part gets" : "parts get"} a customer or brand added</span>}
            <span className="t-bad"><b>{res.rows.filter((r) => r.outcome === "invalid").length}</b> not usable</span>
          </div>
          {res.customerTags && res.customerTags.length > 0 && (
            <p className="muted">Customers from the numbers filled in{customerId ? " and the customer picked" : ""}: {res.customerTags.map((t) => <span key={t.customer} className="chip">{t.customer} · {t.parts} {res.saved ? "tagged" : "to tag"}</span>)}</p>
          )}
          {res.brandTags && res.brandTags.length > 0 && (
            <p className="muted">Brands{brandId ? " (the brand picked and the file's Brand column)" : " from the file's Brand column"}: {res.brandTags.map((t) => <span key={t.brand} className="chip">{t.brand} · {t.parts} {res.saved ? "tagged" : "to tag"}</span>)}</p>
          )}
          {!res.saved && res.customersNotOnList?.map((n) => (
            <div key={n.name} className="banner">
              <b>{n.name}</b> isn't on the customer list: {n.parts} {n.parts === 1 ? "part has" : "parts have"} its {n.labels.join(", ")} filled in, but won't be tagged to {n.name}.
              {can("lines.manage") ? <> <button className="mini" disabled={busy} onClick={async () => {
                try { await api("/api/eng/customers", { method: "POST", body: { name: n.name, isHidden: false, numberFields: n.fields } }); onSaved(); await send(false); } catch (e) { setError((e as Error).message); }
              }}>Add {n.name} to the customer list</button></> : " Ask an Admin to add it under Admin > Customers."}
            </div>
          ))}
          {res.allTabs ? (
            <ul className="results-list">{res.tabs.map((t) => (
              <li key={t.tab} className={t.skipped ? "r-invalid" : "r-created"}>
                <span className="r-tag">{t.skipped ? "Skipped" : t.isNew ? (res.saved ? "New line added" : "New line") : "Line"}</span>
                <span className="b">{t.tab.trim() || "(no name)"}</span>{t.line && t.line !== t.tab.trim() && <span>→ {t.line}</span>}
                {t.skipped ? <span className="r-msg">{t.skipped}</span> : <span className="r-msg">{t.add} to add · {t.skip} skipped · {t.invalid} not usable
                  {t.headers && <> · columns: {Object.values(t.headers).join(", ")}</>}{t.unused && t.unused.length > 0 && <> · <b>not imported:</b> {t.unused.join(", ")}</>}</span>}
              </li>))}</ul>
          ) : res.headers && (
            <p className="muted">Columns found: {Object.entries(res.headers).map(([k, v]) => <span key={k} className="chip">{v}</span>)}
              {res.unused && res.unused.length > 0 && <> · <b>Not imported:</b> {res.unused.join(", ")}</>}
              {res.missing?.includes("Drawing number") && <b className="flag"> No Drawing number column, so Link drawings will have nothing to match for these parts.</b>}
            </p>
          )}
          <p className="muted">Into {where}. Values are saved exactly as written; blanks stay blank. Existing parts are never overwritten; with a customer, an existing part only gets that customer added. No drawings are linked by importing.
            {res.newCustomers && res.newCustomers.length > 0 && <> {res.saved ? "Added to" : "Will be added to"} the customer list from the file's Customer column: <b>{res.newCustomers.join(", ")}</b>.</>}
            {res.newBrands && res.newBrands.length > 0 && <> {res.saved ? "Added to" : "Will be added to"} the brand list from the file's Brand column: <b>{res.newBrands.join(", ")}</b>.</>}
            {adds > SHOW_ADDS && ` The first ${SHOW_ADDS} parts to add are listed below, with every row that won't be added.`}</p>
          <div className="sheet-scroll short">
            <table className="sheet">
              <thead><tr>{res.allTabs && <th>Tab</th>}<th>Row</th><th>Result</th><th>Part number</th><th>Description</th><th>Drawing number</th><th>UPC</th><th>Customers</th><th>Brands</th><th>Note</th></tr></thead>
              <tbody>
                {shown.map((r) => (
                  <tr key={`${r.tab}-${r.row}`} className={`o-${r.outcome}`}>
                    {res.allTabs && <td>{r.tab}</td>}
                    <th>{r.row}</th><td><span className={`otag o-${r.outcome}`}>{r.outcome === "add" ? (res.saved ? "Added" : "Add") : r.outcome === "skip" ? "Skip" : r.outcome === "customer" ? (res.saved ? "Tag added" : "Add tag") : "Not usable"}</span></td>
                    <td>{r.partNumber}</td><td>{r.description}</td><td>{r.drawingNumber}</td><td className="mono">{r.upc}</td><td>{r.customers?.length ? r.customers.join(", ") : r.customer}</td><td>{r.brands?.join(", ")}</td><td className="note">{r.message}</td>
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
