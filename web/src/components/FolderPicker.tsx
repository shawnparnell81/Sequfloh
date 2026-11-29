import { useEffect, useState } from "react";
import { api, type Browse } from "../lib/api";
import { Modal } from "./Modal";

/** Browse the File Explorer's folders and pick one (the top level counts as a folder too). */
export function FolderPicker({ title, button, note, onClose, onPick }: { title: string; button: string; note?: string; onClose: () => void; onPick: (id: string | null, path: string) => void }) {
  const [at, setAt] = useState<string | null>(null);
  const [data, setData] = useState<Browse | null>(null);
  useEffect(() => { api<Browse>(`/api/files/browse${at ? `?folderId=${at}` : ""}`).then(setData).catch(() => setData(null)); }, [at]);
  const path = ["Files", ...(data?.breadcrumb.map((c) => c.name) ?? [])].join(" / ");
  return (
    <Modal title={title} onClose={onClose} actions={<button className="rb primary" disabled={!data} onClick={() => onPick(at, path)}>{button}</button>}>
      <div className="fpick-crumbs"><button className="linkish" onClick={() => setAt(null)}>Files</button>{data?.breadcrumb.map((c) => <span key={c.id}> / <button className="linkish" onClick={() => setAt(c.id)}>{c.name}</button></span>)}</div>
      <div className="fpick-list">
        {data?.folders.length === 0 && <div className="muted">No folders inside. It will save right here.</div>}
        {data?.folders.map((f) => <button key={f.id} onClick={() => setAt(f.id)}>▸ {f.name}<small>{f.items} items</small></button>)}
      </div>
      {note && <p className="muted small">{note}</p>}
    </Modal>
  );
}
