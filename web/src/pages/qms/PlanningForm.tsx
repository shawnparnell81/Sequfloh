import { useEffect, useRef, useState } from "react";
import { api, ApiError } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import { fileStem, withTypedName } from "../../lib/forms";
import { saveToComputer } from "../../lib/save";
import { FolderPicker } from "../../components/FolderPicker";
import { Modal } from "../../components/Modal";
import {
  addGridRow, collect, fromDateInput, removeGridRow, setCell, sheetTone, toDateInput,
  type SheetPage,
} from "../../lib/planningSheet";

type Kind = "apqp" | "ppap" | "pfmea" | "control-plan";
type Loaded = { sheets: SheetPage[]; updatedAt: string; editable: boolean; downloadName: string; productLine: string | null; partNumber: string | null };

const PATH: Record<Kind, string> = { apqp: "/api/apqp", ppap: "/api/ppap", pfmea: "/api/pfmea", "control-plan": "/api/control-plans" };

/**
 * A planning workbook opened and filled on the page. Same sheets, columns and formulas as the Excel template.
 * Saving, printing and putting a copy in Files work the way a Validation or Development form does.
 */
export function PlanningForm({ kind, id, recordUpdatedAt, onSaved }: { kind: Kind; id: string; recordUpdatedAt?: string; onSaved?: () => void }) {
  const { can } = useAuth();
  const [sheets, setSheets] = useState<SheetPage[] | null>(null);
  const [tab, setTab] = useState("");
  const [updatedAt, setUpdatedAt] = useState("");
  const [editable, setEditable] = useState(false);
  const [downloadName, setDownloadName] = useState("form.xlsx");
  const [productLine, setProductLine] = useState<string | null>(null);
  const [dirty, setDirty] = useState(false);
  const [note, setNote] = useState("");
  const [error, setError] = useState("");
  const [naming, setNaming] = useState<"files" | "computer" | null>(null);
  const [picking, setPicking] = useState(false);
  const [name, setName] = useState("");
  const [clash, setClash] = useState<{ folderId: string | null; path: string } | null>(null);
  const gen = useRef(0);
  const [editTick, setEditTick] = useState(0);
  const base = PATH[kind];

  const take = (r: Loaded, keepTab = true) => {
    setSheets(r.sheets); setUpdatedAt(r.updatedAt); setEditable(r.editable); setDownloadName(r.downloadName); setProductLine(r.productLine);
    setTab((cur) => keepTab && r.sheets.some((s) => s.name === cur) ? cur : r.sheets[0]?.name ?? "");
    setDirty(false);
  };
  const load = () => api<Loaded>(`${base}/${id}/sheet`).then((r) => take(r, false)).catch((e) => setError(e.message));
  useEffect(() => { load(); }, [id, kind]); // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => { if (recordUpdatedAt && !dirty) load(); }, [recordUpdatedAt]); // eslint-disable-line react-hooks/exhaustive-deps

  const send = async (save: boolean, current: SheetPage[], sent: number) => {
    const body = { save, updatedAt, ...collect(current) };
    const r = await api<{ sheets: SheetPage[]; updatedAt: string; saved: boolean }>(`${base}/${id}/sheet`, { method: "PUT", body });
    if (sent !== gen.current) return r;
    setSheets(r.sheets); setUpdatedAt(r.updatedAt);
    if (save) { setDirty(false); setNote("Saved."); onSaved?.(); }
    return r;
  };
  useEffect(() => {
    if (!dirty || !sheets || !editable || editTick === 0) return;
    const sent = ++gen.current;
    const current = sheets;
    const t = setTimeout(() => { send(false, current, sent).catch(() => undefined); }, 400);
    return () => clearTimeout(t);
  }, [editTick]); // eslint-disable-line react-hooks/exhaustive-deps

  const edit = (fn: (list: SheetPage[]) => SheetPage[]) => {
    setSheets((cur) => cur && fn(cur)); setDirty(true); setEditTick((n) => n + 1); setNote(""); setError("");
  };
  const save = async () => {
    if (!sheets) return;
    const sent = ++gen.current;
    try { await send(true, sheets, sent); setError(""); }
    catch (e) { setError((e as Error).message); }
  };
  const openTab = (row: number, gridFirst: number | null) => {
    if (!sheets || gridFirst == null) return;
    const prefix = String(row - gridFirst + 1).padStart(2, "0");
    const hit = sheets.find((s) => s.name.startsWith(prefix));
    if (hit) setTab(hit.name);
  };

  const resolved = () => withTypedName(downloadName, name);
  const startName = (which: "files" | "computer") => { setName(fileStem(downloadName)); setError(""); setNaming(which); };
  const saveCopy = async (folderId: string | null, path: string, asNewVersion = false) => {
    const check = resolved();
    if (check.error) { setError(check.error); return; }
    try {
      if (dirty && sheets) { const sent = ++gen.current; await send(true, sheets, sent); }
      const r = await api<{ fileName: string; version: number; outcome: string }>(`${base}/${id}/save-copy`, { method: "POST", body: { folderId, fileName: name.trim() || null, asNewVersion } });
      setPicking(false); setClash(null); setNaming(null);
      setNote(`Saved to ${path} as ${r.fileName}${r.outcome === "versioned" ? ` (version ${r.version})` : ""}.`);
    } catch (e) {
      if (e instanceof ApiError && e.status === 409 && /already in that folder/.test(e.message)) { setPicking(false); setNaming(null); setClash({ folderId, path }); }
      else setError((e as Error).message);
    }
  };
  const toComputer = async () => {
    const check = resolved();
    if (check.error) { setError(check.error); return; }
    try {
      if (dirty && sheets) { const sent = ++gen.current; await send(true, sheets, sent); }
      const r = await saveToComputer(`${base}/${id}/workbook`, check.name);
      setNaming(null);
      if (r === "saved") setNote(`Saved ${check.name} to your computer.`);
      if (r === "downloaded") setNote(`Downloading ${check.name}.`);
    } catch (e) { setError((e as Error).message); }
  };

  if (!sheets) return error ? <div className="error">{error}</div> : <p className="muted">Opening the form…</p>;
  const ext = downloadName.includes(".") ? "." + downloadName.split(".").pop() : "";
  return (
    <div className="psheet-wrap">
      {error && <div className="error" onClick={() => setError("")}>{error}</div>}
      {note && <div className="note-ok no-print" onClick={() => setNote("")}>{note}</div>}
      <div className="psheet-actions no-print">
        {editable && <button className="btn primary" disabled={!dirty} onClick={save}>Save</button>}
        {editable && dirty && <button className="btn" onClick={() => { setDirty(false); load(); }}>Cancel</button>}
        <button className="btn" onClick={() => window.print()}>Print</button>
        <a className="btn" href={`${base}/${id}/workbook`}>Download</a>
        {can("files.upload") && <button className="btn" onClick={() => startName("files")}>Save to Files…</button>}
        <button className="btn" onClick={() => startName("computer")}>Save to my computer</button>
        {dirty && <span className="muted small">Unsaved changes</span>}
      </div>
      {sheets.length > 1 && (
        <div className="psheet-tabs no-print">{sheets.map((s) => <button key={s.name} className={s.name === tab ? "on" : ""} onClick={() => setTab(s.name)}>{s.name}</button>)}</div>
      )}
      {sheets.map((s) => (
        <section key={s.name} className={`psheet${s.landscape ? " landscape" : ""}${s.name === tab ? "" : " other"}`}>
          <table>
            <colgroup>{s.widths.map((w, i) => <col key={i} style={{ width: `${Math.max(w, 4) * 8}px` }} />)}{editable && s.canAdd && <col className="no-print" />}</colgroup>
            <tbody>
              {s.rows.map((r) => (
                <tr key={r.number}>
                  {r.cells.map((c) => {
                    const tone = c.kind === "calc" ? sheetTone(c.text) : null;
                    const header = s.gridFirst != null && r.number === s.gridFirst - 1;
                    return (
                      <td key={c.col} colSpan={c.colSpan} rowSpan={c.rowSpan > 1 ? c.rowSpan : undefined}
                        className={`k-${c.kind}${c.fill ? ` fill-${c.fill}` : ""}${tone ? ` tone-${tone}` : ""}${header ? " head" : ""}${c.bold ? " b" : ""}${c.italic ? " i" : ""}`}>
                        {c.kind === "input" && editable ? (
                          c.options ? (
                            <select aria-label={c.text || "choice"} value={c.text} onChange={(e) => edit((list) => list.map((x) => x.name === s.name ? setCell(x, r.number, c.col, e.target.value) : x))}>
                              <option value="" />
                              {c.options.filter((o) => o !== "").map((o) => <option key={o}>{o}</option>)}
                            </select>
                          ) : c.date ? (
                            <input type="date" aria-label="date" value={toDateInput(c.text)} onChange={(e) => edit((list) => list.map((x) => x.name === s.name ? setCell(x, r.number, c.col, e.target.value ? fromDateInput(e.target.value) : "") : x))} />
                          ) : (
                            <input aria-label={c.text || "cell"} value={c.text} inputMode={c.min != null ? "numeric" : undefined}
                              onChange={(e) => edit((list) => list.map((x) => x.name === s.name ? setCell(x, r.number, c.col, e.target.value) : x))} />
                          )
                        ) : c.text === "Open sheet" ? <button type="button" className="linkish" onClick={() => openTab(r.number, s.gridFirst)}>{c.text}</button> : <span>{c.text}</span>}
                      </td>
                    );
                  })}
                  {editable && s.canAdd && s.gridFirst != null && s.gridLast != null && s.gridLast > s.gridFirst && r.number >= s.gridFirst && r.number <= s.gridLast && (
                    <td className="no-print row-x"><button className="mini danger" title="Remove row" onClick={() => edit((list) => list.map((x) => x.name === s.name ? removeGridRow(x, r.number) : x))}>×</button></td>
                  )}
                </tr>
              ))}
            </tbody>
          </table>
          {editable && s.canAdd && <button className="mini no-print" onClick={() => edit((list) => list.map((x) => x.name === s.name ? addGridRow(x) : x))}>+ Row</button>}
        </section>
      ))}
      {naming === "files" && <Modal title="Save to Files" onClose={() => setNaming(null)}
        actions={<button className="rb primary" onClick={() => { const check = resolved(); if (check.error) setError(check.error); else { setNaming(null); setPicking(true); } }}>Pick a folder</button>}>
        <div className="fields"><label>File name <small>Type any name, for example the company number. The {ext || "original"} extension is kept.</small>
          <input className="mono" value={name} onChange={(e) => setName(e.target.value)} autoFocus /></label></div>
        <p className="muted">{productLine ? `This part is on ${productLine}. Pick that product line's folder if that's where this copy belongs.` : "Pick the folder this copy belongs in."} The name is whatever you type.</p>
      </Modal>}
      {naming === "computer" && <Modal title="Save to my computer" onClose={() => setNaming(null)}
        actions={<button className="rb primary" onClick={toComputer}>Save</button>}>
        <div className="fields"><label>File name <small>Type any name. The {ext || "original"} extension is kept.</small>
          <input className="mono" value={name} onChange={(e) => setName(e.target.value)} autoFocus /></label></div>
      </Modal>}
      {picking && <FolderPicker title={`Save ${resolved().name} to Files`} button="Save here" onClose={() => { setPicking(false); setNaming("files"); }}
        note="If that name is already in the folder, you can save it as a new version or pick another folder." onPick={(fid, path) => saveCopy(fid, path)} />}
      {clash && <Modal title={`${resolved().name} is already in that folder`} onClose={() => setClash(null)}
        actions={<><button className="rb" onClick={() => { setClash(null); setPicking(true); }}>Pick another folder</button>
          <button className="rb primary" onClick={() => saveCopy(clash.folderId, clash.path, true)}>Save as a new version of it</button></>}>
        <p>{clash.path} already has a file with that name. Names are never changed, so save it as that file's next version or pick another folder.</p>
      </Modal>}
    </div>
  );
}
