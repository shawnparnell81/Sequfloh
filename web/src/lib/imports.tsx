import { useEffect, useRef, useState, type ReactNode } from "react";
import { api, upload } from "./api";
import { fromInput, type Picked } from "./files";
import { Modal } from "../components/Modal";

/** Sequfloh's attachment types: work instructions, procedures and inspection request files (10 MB each). */
export const ATTACHMENT_TYPES = [".png", ".jpg", ".jpeg", ".gif", ".webp", ".pdf", ".txt", ".csv", ".xlsx", ".docx"];
/** Sequfloh's completed-form types (20 MB each). */
export const COMPLETED_FORM_TYPES = [".xlsx", ".xlsm", ".xls", ".csv", ".docx", ".doc", ".pdf"];
export const MB = 1024 * 1024;

let cache: Promise<boolean> | null = null;
/** Whether Admin · Imports is on. Every Import button hides while it's off (the server refuses imports too). */
export function useImportsOn(): boolean {
  const [on, setOn] = useState(false);
  useEffect(() => {
    let live = true;
    (cache ??= api<{ importsEnabled?: boolean }>("/api/config").then((c) => c.importsEnabled !== false).catch(() => { cache = null; return true; })).then((v) => live && setOn(v));
    return () => { live = false; };
  }, []);
  return on;
}
export const forgetImportsOn = () => { cache = null; };

type State = "skipped" | "waiting" | "importing" | "imported" | "failed";
type Item = Picked & { state: State; note?: string };
const SYSTEM = [".ds_store", "thumbs.db", "desktop.ini"];
const ext = (n: string) => { const i = n.lastIndexOf("."); return i < 0 ? "" : n.slice(i).toLowerCase(); };
const LABEL: Record<State, string> = { skipped: "Skipped", waiting: "Waiting", importing: "Importing…", imported: "Imported", failed: "Failed" };
const TONE: Record<State, string> = { skipped: "warn", waiting: "draft", importing: "review", imported: "ok", failed: "off" };

function classify(list: Picked[], accept: string[], max: number): Item[] {
  return list.map((p) => {
    const name = p.file.name.toLowerCase();
    const why = SYSTEM.includes(name) || name.startsWith("~$") || p.path.split("/").some((s) => s.startsWith(".")) ? "system or hidden file"
      : !accept.includes(ext(name)) ? `file type not accepted here (${ext(name) || "no extension"})`
        : p.file.size === 0 ? "empty file" : p.file.size > max ? `larger than ${Math.round(max / MB)} MB` : null;
    return { ...p, state: why ? "skipped" : "waiting", note: why ?? undefined } as Item;
  }).sort((a, b) => a.path.localeCompare(b.path));
}

/**
 * Import file and Import folder, as in Sequfloh. Files of other types are skipped with the reason; each accepted file is sent on its own with its result,
 * under its own name (nothing is renamed or replaced). Hidden while Admin · Imports is off.
 */
export function ImportButtons({ accept, maxBytes, send, onDone, what = "file", note, ready = true, settings }: {
  accept: string[]; maxBytes: number; send: (file: File, path: string) => Promise<unknown>; onDone?: () => void; what?: string; note?: ReactNode; ready?: boolean; settings?: ReactNode;
}) {
  const on = useImportsOn();
  const fileInput = useRef<HTMLInputElement>(null);
  const dirInput = useRef<HTMLInputElement>(null);
  const [items, setItems] = useState<Item[] | null>(null);
  const [busy, setBusy] = useState(false);
  const [done, setDone] = useState(false);
  if (!on) return null;
  const pick = (list: FileList | null) => { const p = fromInput(list); if (p.length) { setItems(classify(p, accept, maxBytes)); setDone(false); } };
  const start = async () => {
    if (!items) return;
    setBusy(true);
    const next = [...items];
    for (let i = 0; i < next.length; i++) {
      if (next[i].state !== "waiting") continue;
      next[i] = { ...next[i], state: "importing" }; setItems([...next]);
      try { await send(next[i].file, next[i].path); next[i] = { ...next[i], state: "imported" }; }
      catch (e) { next[i] = { ...next[i], state: "failed", note: (e as Error).message || "Couldn't import this file." }; }
      setItems([...next]);
    }
    setBusy(false); setDone(true); onDone?.();
  };
  const count = (s: State) => items?.filter((x) => x.state === s).length ?? 0;
  const toDo = count("waiting");
  const plural = (n: number) => `${n} ${what}${n === 1 ? "" : "s"}`;
  return <>
    <button type="button" className="btn" onClick={() => { if (fileInput.current) { fileInput.current.value = ""; fileInput.current.click(); } }}>Import file</button>
    <button type="button" className="btn" onClick={() => { if (dirInput.current) { dirInput.current.value = ""; dirInput.current.click(); } }}>Import folder</button>
    <input ref={fileInput} type="file" multiple hidden accept={accept.join(",")} onChange={(e) => pick(e.target.files)} />
    <input ref={dirInput} type="file" multiple hidden {...{ webkitdirectory: "", directory: "" }} onChange={(e) => pick(e.target.files)} />
    {items && (
      <Modal wide title={`Import ${what}s`} onClose={() => { if (!busy) setItems(null); }}
        actions={!done && <button className="rb primary" disabled={busy || toDo === 0 || !ready} onClick={start}>{busy ? "Importing…" : `Import ${plural(toDo)}`}</button>}>
        <p className="muted">Accepted here: {accept.join(", ")}, up to {Math.round(maxBytes / MB)} MB each. Every file keeps its own name; nothing already here is replaced.</p>
        {note && <p className="muted">{note}</p>}
        {!done && !busy && settings}
        <p><span className="state ok">Imported {count("imported")}</span> <span className="state warn">Skipped {count("skipped")}</span> <span className="state off">Failed {count("failed")}</span>{toDo > 0 && <> <span className="state">To import {toDo}</span></>}</p>
        {done && <p className="save-note">Finished: {plural(count("imported"))} imported, {count("skipped")} skipped, {count("failed")} failed.</p>}
        <div className="scroll-box"><table className="grid-table compact">
          <thead><tr><th>File</th><th>Result</th><th>Reason</th></tr></thead>
          <tbody>{items.map((x) => <tr key={x.path} className="static"><td className="mono small">{x.path}</td><td><span className={`stat t-${TONE[x.state]}`}>{LABEL[x.state]}</span></td><td className="small">{x.note ?? ""}</td></tr>)}</tbody>
        </table></div>
      </Modal>
    )}
  </>;
}

/** Sends one file as a form upload with extra fields. */
export function sendFile(url: string, extra: Record<string, string> = {}) {
  return (file: File) => { const fd = new FormData(); fd.append("file", file); Object.entries(extra).forEach(([k, v]) => fd.append(k, v)); return upload(url, fd); };
}
