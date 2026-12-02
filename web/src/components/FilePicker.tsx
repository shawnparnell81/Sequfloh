import { useEffect, useState } from "react";
import { api, type Browse } from "../lib/api";
import { Modal } from "./Modal";

/** Browse the File Room and pick one file. */
export function FilePicker({ title, button, note, onClose, onPick }: { title: string; button: string; note?: string; onClose: () => void; onPick: (id: string, path: string, name: string) => void }) {
  const [at, setAt] = useState<string | null>(null);
  const [data, setData] = useState<Browse | null>(null);
  const [picked, setPicked] = useState<{ id: string; name: string } | null>(null);
  useEffect(() => { setPicked(null); api<Browse>(`/api/files/browse${at ? `?folderId=${at}` : ""}`).then(setData).catch(() => setData(null)); }, [at]);
  const folderPath = ["Files", ...(data?.breadcrumb.map((c) => c.name) ?? [])].join(" / ");
  return (
    <Modal title={title} onClose={onClose} actions={<button className="rb primary" disabled={!picked} onClick={() => picked && onPick(picked.id, `${folderPath} / ${picked.name}`, picked.name)}>{button}</button>}>
      <div className="fpick-crumbs"><button className="linkish" onClick={() => setAt(null)}>Files</button>{data?.breadcrumb.map((c) => <span key={c.id}> / <button className="linkish" onClick={() => setAt(c.id)}>{c.name}</button></span>)}</div>
      <div className="fpick-list">
        {data?.folders.map((f) => <button key={f.id} onClick={() => setAt(f.id)}>▸ {f.name}<small>{f.items} items</small></button>)}
        {data?.files.map((f) => <button key={f.id} className={picked?.id === f.id ? "on" : ""} onClick={() => setPicked({ id: f.id, name: f.name })}>{f.name}</button>)}
        {data && data.folders.length === 0 && data.files.length === 0 && <div className="muted">Nothing in this folder.</div>}
      </div>
      {note && <p className="muted small">{note}</p>}
    </Modal>
  );
}
