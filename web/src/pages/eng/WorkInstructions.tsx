import { useCallback, useEffect, useState } from "react";
import { NewInspectionButton } from "../../lib/floor";
import { Link, useNavigate } from "react-router-dom";
import { api, upload } from "../../lib/api";
import { ATTACHMENT_TYPES, ImportButtons, MB, sendFile } from "../../lib/imports";
import { useAuth } from "../../lib/auth";
import type { Line, WiFolder, WiRow } from "../../lib/eng";
import { statusTone } from "../../lib/eng";
import { PrintButton } from "../../components/RecordBar";
import { Modal } from "../../components/Modal";
import { fmtDate } from "../admin/AdminFrame";
import { EngFrame } from "./EngFrame";

const STATUSES = ["", "Draft", "In review", "Released", "Archived"];

export function WorkInstructions() {
  const { can } = useAuth();
  const navigate = useNavigate();
  const [rows, setRows] = useState<WiRow[] | null>(null);
  const [lines, setLines] = useState<Line[]>([]);
  const [folders, setFolders] = useState<WiFolder[]>([]);
  const [openFolders, setOpenFolders] = useState<Set<string>>(new Set());
  const [folderId, setFolderId] = useState("");
  const [sel, setSel] = useState<Set<string>>(new Set());
  const [moving, setMoving] = useState(false);
  const [managing, setManaging] = useState(false);
  const [status, setStatus] = useState("");
  const [q, setQ] = useState("");
  const [adding, setAdding] = useState(false);
  const [error, setError] = useState("");
  const canEdit = can("wi.edit");

  const loadFolders = useCallback(() => api<WiFolder[]>("/api/eng/wi/folders").then(setFolders).catch(() => undefined), []);
  const load = useCallback(() => {
    // The top of the list (no folder open, no search) is the work instructions that have no folder, so the ones already here stay where they are.
    // A search from the top still looks through every work instruction, the same as the old search box. Opening a folder lists that folder.
    const searchingAll = folderId === "" && q.trim().length > 0;
    const scope = folderId === "none" || (folderId === "" && !searchingAll) ? "&unfiled=true" : folderId && folderId !== "none" ? `&folderId=${encodeURIComponent(folderId)}` : "";
    return api<WiRow[]>(`/api/eng/wi?status=${encodeURIComponent(status)}&q=${encodeURIComponent(q)}${scope}`)
      .then((r) => { setRows(r); setSel((s) => new Set([...s].filter((id) => r.some((x) => x.id === id)))); })
      .catch((e) => setError(e.message));
  }, [status, q, folderId]);
  const reload = () => { load(); loadFolders(); };
  useEffect(() => { const t = setTimeout(load, 150); return () => clearTimeout(t); }, [load]);
  useEffect(() => { loadFolders(); }, [loadFolders]);
  useEffect(() => { api<Line[]>("/api/eng/lines").then(setLines).catch(() => undefined); }, []);

  const paths = folderPaths(folders);
  const openFolderId = folderId && folderId !== "none" ? folderId : "";
  const toggle = (id: string) => setSel((s) => { const n = new Set(s); if (n.has(id)) n.delete(id); else n.add(id); return n; });
  const importSend = useCallback((file: File) => {
    const extra: Record<string, string> = {};
    if (openFolderId) extra.folderId = openFolderId;
    return sendFile("/api/eng/wi/import", extra)(file);
  }, [openFolderId]);

  return (
    <EngFrame title="Work Instructions" wide actions={<><NewInspectionButton />{canEdit && <ImportButtons accept={ATTACHMENT_TYPES} maxBytes={10 * MB} send={importSend} onDone={reload} what="file" note="Each file becomes its own Draft work instruction. Its number and title are the file name without the extension; the revision is left blank for you to type. A file whose name matches an existing number is skipped." />}{canEdit && <button className="btn primary" onClick={() => setAdding(true)}>+ New work instruction</button>}</>}>
      {error && <div className="error">{error}</div>}
      <div className="pm-tools no-print">
        <input type="search" className="pm-search" placeholder="Search number or title" value={q} onChange={(e) => setQ(e.target.value)} />
        <div className="chips-filter">{STATUSES.map((s) => <button key={s} className={status === s ? "on" : ""} onClick={() => setStatus(s)}>{s || "Current"}</button>)}</div>
        <select value={folderId === "" ? "all" : folderId} onChange={(e) => setFolderId(e.target.value === "all" ? "" : e.target.value)} aria-label="Work instruction folder">
          <option value="all">All folders</option>
          <option value="none">Not in a folder</option>
          {paths.map((f) => <option key={f.id} value={f.id}>{f.path} ({f.workInstructions})</option>)}
        </select>
        {canEdit && <button className="btn ghost" onClick={() => setManaging(true)}>Folders</button>}
        <span className="spacer" />
        {canEdit && sel.size > 0 && <button className="btn primary" onClick={() => setMoving(true)}>Move {sel.size} to folder…</button>}
        <PrintButton />
      </div>
      <nav className="crumbs no-print" aria-label="Work instruction folder path">
        <button type="button" className={folderId === "" ? "here" : ""} onClick={() => setFolderId("")}>Work instructions</button>
        {folderId && folderId !== "none" && crumbsFor(folders, folderId).map((c) => (
          <span key={c.id}><i>/</i><button type="button" className={c.id === folderId ? "here" : ""} onClick={() => setFolderId(c.id)}>{c.name}</button></span>
        ))}
        {folderId === "none" && <span><i>/</i><button type="button" className="here">Not in a folder</button></span>}
      </nav>
      <div className="df-layout">
        <aside className="df-tree no-print" aria-label="Work instruction folders">
          <button type="button" className={`df-node${folderId === "" ? " on" : ""}`} onClick={() => setFolderId("")}>Work instructions</button>
          <FolderBranch folders={folders} parentId={null} depth={0} current={folderId} open={openFolders} onToggle={(id) => setOpenFolders((s) => { const n = new Set(s); if (n.has(id)) n.delete(id); else n.add(id); return n; })} onPick={setFolderId} />
          <button type="button" className={`df-node${folderId === "none" ? " on" : ""}`} onClick={() => setFolderId("none")}>Not in a folder</button>
        </aside>
        <div className="df-main">
          {(() => {
            const parent = openFolderId || null;
            const kids = folderId === "none" ? [] : folders.filter((f) => (f.parentId ?? null) === parent).sort((a, b) => a.name.localeCompare(b.name, undefined, { sensitivity: "base" }));
            return kids.length > 0 && !q.trim() ? (
              <ul className="df-subfolders no-print">
                {kids.map((f) => <li key={f.id}><button type="button" onClick={() => setFolderId(f.id)}>📁 {f.name}</button> <span className="muted small">{f.workInstructions} work instruction{f.workInstructions === 1 ? "" : "s"}</span></li>)}
              </ul>
            ) : null;
          })()}
          {rows && rows.length > 0 && (
            <table className="grid-table">
              <thead><tr>{canEdit && <th className="no-print"><input type="checkbox" aria-label="Pick all" checked={rows.length > 0 && rows.every((w) => sel.has(w.id))} onChange={(e) => setSel(e.target.checked ? new Set(rows.map((w) => w.id)) : new Set())} /></th>}<th>Number</th><th>Title</th><th>Product line</th><th>Rev</th><th>Status</th><th>Approved</th><th>File</th></tr></thead>
              <tbody>{rows.map((w) => (
                <tr key={w.id} className={sel.has(w.id) ? "picked" : ""} onClick={() => navigate(`/engineering/wi/${w.id}`)}>
                  {canEdit && <td className="no-print" onClick={(e) => e.stopPropagation()}><input type="checkbox" aria-label={`Pick ${w.number}`} checked={sel.has(w.id)} onChange={() => toggle(w.id)} /></td>}
                  <td className="strong mono"><Link to={`/engineering/wi/${w.id}`}>{w.number}</Link></td>
                  <td>{w.title}</td><td>{w.lineName ?? <span className="muted">—</span>}</td><td className="mono">{w.revision}</td>
                  <td><span className={`stat t-${statusTone(w.status)}`}>{w.status}</span></td>
                  <td>{w.approvedAt && `${w.approvedByName} · ${fmtDate(w.approvedAt)}`}</td>
                  <td className="mono small">{w.fileName}</td>
                </tr>))}</tbody>
            </table>
          )}
          {rows?.length === 0 && <div className="drop-empty"><b>No work instructions{status ? ` ${status.toLowerCase()}` : ""}</b>{canEdit && <span>Use New work instruction to add one from a Word, PDF or Excel file.</span>}</div>}
        </div>
      </div>
      {adding && <NewWi lines={lines} folderId={openFolderId} folderName={folders.find((f) => f.id === openFolderId)?.name ?? ""} onClose={() => setAdding(false)} onSaved={(id) => navigate(`/engineering/wi/${id}`)} />}
      {moving && <MoveToFolder ids={[...sel]} folders={folders} onClose={() => setMoving(false)} onSaved={() => { setMoving(false); setSel(new Set()); reload(); }} />}
      {managing && <ManageFolders folders={folders} onClose={() => setManaging(false)} onChanged={reload} />}
    </EngFrame>
  );
}

/** Folder path "RPN_Work_Instructions / Batch", using each folder's own name exactly. */
export function folderPaths(folders: WiFolder[]): { id: string; path: string; workInstructions: number }[] {
  const byId = new Map(folders.map((f) => [f.id, f]));
  const pathOf = (f: WiFolder) => {
    const parts: string[] = [];
    let cur: WiFolder | undefined = f;
    const seen = new Set<string>();
    while (cur && !seen.has(cur.id)) { seen.add(cur.id); parts.unshift(cur.name); cur = cur.parentId ? byId.get(cur.parentId) : undefined; }
    return parts.join(" / ");
  };
  return folders.map((f) => ({ id: f.id, path: pathOf(f), workInstructions: f.workInstructions })).sort((a, b) => a.path.localeCompare(b.path, undefined, { sensitivity: "base" }));
}

function crumbsFor(folders: WiFolder[], id: string): { id: string; name: string }[] {
  const byId = new Map(folders.map((f) => [f.id, f]));
  const out: { id: string; name: string }[] = [];
  let cur = byId.get(id);
  const seen = new Set<string>();
  while (cur && !seen.has(cur.id)) { seen.add(cur.id); out.unshift({ id: cur.id, name: cur.name }); cur = cur.parentId ? byId.get(cur.parentId) : undefined; }
  return out;
}

function FolderBranch({ folders, parentId, depth, current, open, onToggle, onPick }: { folders: WiFolder[]; parentId: string | null; depth: number; current: string; open: Set<string>; onToggle: (id: string) => void; onPick: (id: string) => void }) {
  const kids = folders.filter((f) => (f.parentId ?? null) === parentId).sort((a, b) => a.name.localeCompare(b.name, undefined, { sensitivity: "base" }));
  return <>{kids.map((f) => {
    const hasKids = folders.some((x) => x.parentId === f.id);
    const expanded = open.has(f.id);
    return (
      <div key={f.id}>
        <div className="df-row" style={{ paddingLeft: depth * 14 }}>
          {hasKids
            ? <button type="button" className="df-twist" aria-label={expanded ? `Collapse ${f.name}` : `Expand ${f.name}`} onClick={() => onToggle(f.id)}>{expanded ? "▾" : "▸"}</button>
            : <span className="df-twist" />}
          <button type="button" className={`df-node${current === f.id ? " on" : ""}`} onClick={() => { onPick(f.id); if (hasKids && !expanded) onToggle(f.id); }}>{f.name} <span className="muted small">({f.workInstructions})</span></button>
        </div>
        {hasKids && expanded && <FolderBranch folders={folders} parentId={f.id} depth={depth + 1} current={current} open={open} onToggle={onToggle} onPick={onPick} />}
      </div>
    );
  })}</>;
}

function NewWi({ lines, folderId, folderName, onClose, onSaved }: { lines: Line[]; folderId: string; folderName: string; onClose: () => void; onSaved: (id: string) => void }) {
  const [f, setF] = useState({ number: "", title: "", revision: "", lineId: "", note: "" });
  const [file, setFile] = useState<File | null>(null);
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  const send = async () => {
    setBusy(true);
    try {
      const form = new FormData();
      Object.entries(f).forEach(([k, v]) => v && form.append(k, v));
      if (folderId) form.append("folderId", folderId);
      form.append("file", file!);
      const r = await upload<{ id: string }>("/api/eng/wi", form);
      onSaved(r.id);
    } catch (e) { setError((e as Error).message); }
    setBusy(false);
  };
  return (
    <Modal title="New work instruction" onClose={onClose}
      actions={<button className="rb primary" disabled={busy || !file || !f.number.trim() || !f.title.trim() || !f.revision.trim()} onClick={send}>{busy ? "Saving…" : "Save as draft"}</button>}>
      {error && <div className="error">{error}</div>}
      {folderName && <p className="hint">Saved in {folderName}. The number, title and revision are still what you type.</p>}
      <div className="fields">
        <label>Number <small>your WI number</small><input value={f.number} onChange={(e) => setF({ ...f, number: e.target.value })} autoFocus /></label>
        <label>Title<input value={f.title} onChange={(e) => setF({ ...f, title: e.target.value })} /></label>
        <label>Revision<input value={f.revision} onChange={(e) => setF({ ...f, revision: e.target.value })} /></label>
        <label>Product line <small>optional</small><select value={f.lineId} onChange={(e) => setF({ ...f, lineId: e.target.value })}><option value="">None</option>{lines.map((l) => <option key={l.id} value={l.id}>{l.name}</option>)}</select></label>
        <label>File <small>kept exactly as named</small><input type="file" onChange={(e) => setFile(e.target.files?.[0] ?? null)} /></label>
      </div>
    </Modal>
  );
}

/** Move picked work instructions into a folder. Numbers, titles, revisions and files stay exactly as they are. */
function MoveToFolder({ ids, folders, onClose, onSaved }: { ids: string[]; folders: WiFolder[]; onClose: () => void; onSaved: () => void }) {
  const [target, setTarget] = useState("");
  const [newName, setNewName] = useState("");
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  const move = async () => {
    setBusy(true);
    try {
      let dest: string | null = target === "new" ? null : target || null;
      if (target === "new") dest = (await api<{ id: string }>("/api/eng/wi/folders", { method: "POST", body: { name: newName } })).id;
      await api("/api/eng/wi/move", { method: "POST", body: { workInstructionIds: ids, folderId: dest } });
      onSaved();
    } catch (e) { setError((e as Error).message); }
    setBusy(false);
  };
  return (
    <Modal title={`Move ${ids.length} work instruction${ids.length === 1 ? "" : "s"} to a folder`} onClose={onClose}
      actions={<button className="rb primary" disabled={busy || (target === "new" && !newName.trim())} onClick={move}>{busy ? "Moving…" : "Move"}</button>}>
      {error && <div className="error">{error}</div>}
      <label>Folder<select value={target} onChange={(e) => setTarget(e.target.value)}>
        <option value="">No folder</option>
        {folderPaths(folders).map((f) => <option key={f.id} value={f.id}>{f.path}</option>)}
        <option value="new">+ New folder…</option>
      </select></label>
      {target === "new" && <label>New folder name <small>saved exactly as typed</small><input value={newName} autoFocus onChange={(e) => setNewName(e.target.value)} /></label>}
      <p className="hint">Only the folder changes. Numbers, titles, revisions, statuses and files stay as they are.</p>
    </Modal>
  );
}

function ManageFolders({ folders, onClose, onChanged }: { folders: WiFolder[]; onClose: () => void; onChanged: () => void }) {
  const [name, setName] = useState("");
  const [edit, setEdit] = useState<{ id: string; name: string } | null>(null);
  const [error, setError] = useState("");
  const act = async (fn: () => Promise<unknown>) => { try { await fn(); setError(""); onChanged(); } catch (e) { setError((e as Error).message); } };
  return (
    <Modal title="Work instruction folders" onClose={onClose}>
      {error && <div className="error">{error}</div>}
      <div className="inline-add"><input placeholder="New folder name" value={name} onChange={(e) => setName(e.target.value)} />
        <button className="btn primary" disabled={!name.trim()} onClick={() => act(async () => { await api("/api/eng/wi/folders", { method: "POST", body: { name } }); setName(""); })}>Add</button></div>
      <ul className="folder-list">{folders.map((f) => (
        <li key={f.id}>
          {edit?.id === f.id ? <input value={edit.name} autoFocus onChange={(e) => setEdit({ ...edit, name: e.target.value })} /> : <b>{f.name}</b>}
          <span className="muted small">{f.workInstructions} work instruction{f.workInstructions === 1 ? "" : "s"}</span>
          {edit?.id === f.id
            ? <button className="btn" onClick={() => act(async () => { await api(`/api/eng/wi/folders/${f.id}`, { method: "PUT", body: { name: edit.name } }); setEdit(null); })}>Save</button>
            : <button className="btn ghost" onClick={() => setEdit({ id: f.id, name: f.name })}>Rename</button>}
          <button className="btn ghost danger-text" disabled={f.workInstructions > 0} title={f.workInstructions > 0 ? "Move its work instructions out first." : undefined} onClick={() => act(() => api(`/api/eng/wi/folders/${f.id}`, { method: "DELETE" }))}>Delete</button>
        </li>))}
        {folders.length === 0 && <li className="muted">No work instruction folders yet.</li>}
      </ul>
    </Modal>
  );
}
