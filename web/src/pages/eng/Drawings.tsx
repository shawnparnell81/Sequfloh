import { useCallback, useEffect, useRef, useState, type DragEvent } from "react";
import { Link, useNavigate } from "react-router-dom";
import { api, upload } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import type { DrawingFolder, DrawingRow, Line } from "../../lib/eng";
import { numberFromFileName, REV_STATUSES, shouldListDrawings, statusTone } from "../../lib/eng";
import { fromDrop, fromInput, type Picked } from "../../lib/files";
import { PrintButton } from "../../components/RecordBar";
import { Modal } from "../../components/Modal";
import { EngFrame } from "./EngFrame";
import { LinkByNumber } from "./LinkDialogs";
import { useImportsOn } from "../../lib/imports";

export function Drawings() {
  const { can } = useAuth();
  const importsOn = useImportsOn();
  const navigate = useNavigate();
  const [rows, setRows] = useState<DrawingRow[] | null>(null);
  const [lines, setLines] = useState<Line[]>([]);
  const [lineId, setLineId] = useState("");
  const [folderId, setFolderId] = useState("");
  const [folders, setFolders] = useState<DrawingFolder[]>([]);
  const [openFolders, setOpenFolders] = useState<Set<string>>(new Set());
  const [sel, setSel] = useState<Set<string>>(new Set());
  const [moving, setMoving] = useState(false);
  const [managing, setManaging] = useState(false);
  const [deletingAll, setDeletingAll] = useState(false);
  const [q, setQ] = useState("");
  const [error, setError] = useState("");
  const [picked, setPicked] = useState<Picked[] | null>(null);
  const [linking, setLinking] = useState(false);
  const [dropping, setDropping] = useState(false);
  const filesInput = useRef<HTMLInputElement>(null);
  const folderInput = useRef<HTMLInputElement>(null);

  const loadFolders = useCallback(() => api<DrawingFolder[]>("/api/eng/drawings/folders").then(setFolders).catch(() => undefined), []);
  const load = useCallback(() => {
    // All drawings stays blank until something is typed in search. Opening a folder still lists that folder.
    if (!shouldListDrawings(q, folderId)) { setRows([]); setSel(new Set()); return Promise.resolve(); }
    const f = folderId === "none" ? "&unfiled=true" : folderId ? `&folderId=${folderId}` : "";
    return api<DrawingRow[]>(`/api/eng/drawings?q=${encodeURIComponent(q)}${lineId ? `&lineId=${lineId}` : ""}${f}`).then((r) => { setRows(r); setSel((s) => new Set([...s].filter((id) => r.some((x) => x.id === id)))); }).catch((e) => setError(e.message));
  }, [q, lineId, folderId]);
  const reload = () => { load(); loadFolders(); };
  useEffect(() => { const t = setTimeout(load, 150); return () => clearTimeout(t); }, [load]);
  useEffect(() => { loadFolders(); }, [loadFolders]);
  const canMove = can("drawings.edit");
  const pathById = new Map(folderPaths(folders).map((f) => [f.id, f.path]));
  const toggle = (id: string) => setSel((s) => { const n = new Set(s); if (n.has(id)) n.delete(id); else n.add(id); return n; });
  useEffect(() => { api<Line[]>("/api/eng/lines").then(setLines).catch(() => undefined); }, []);

  const onDrop = async (e: DragEvent) => {
    e.preventDefault(); setDropping(false);
    if (!can("drawings.add")) return;
    const items = await fromDrop(e.dataTransfer);
    if (items.length) setPicked(items);
  };

  return (
    <EngFrame title="Drawings" wide
      actions={<>
        {can("drawings.add") && importsOn && <button className="btn primary" onClick={() => filesInput.current?.click()}>Import drawings</button>}
        {can("drawings.add") && importsOn && <button className="btn dark" onClick={() => folderInput.current?.click()}>Import folder</button>}
      </>}>
      <input ref={filesInput} type="file" multiple hidden onChange={(e) => { const p = fromInput(e.target.files); if (p.length) setPicked(p); e.target.value = ""; }} />
      <input ref={folderInput} type="file" multiple hidden {...{ webkitdirectory: "", directory: "" }} onChange={(e) => { const p = fromInput(e.target.files); if (p.length) setPicked(p); e.target.value = ""; }} />
      {error && <div className="error">{error}</div>}
      <OldLinksNotice onChanged={reload} />
      <div className="pm-tools no-print">
        <input type="search" className="pm-search" placeholder="Search drawing number or title" value={q} onChange={(e) => setQ(e.target.value)} />
        <select value={lineId} onChange={(e) => setLineId(e.target.value)}>
          <option value="">All product lines</option>
          {lines.map((l) => <option key={l.id} value={l.id}>{l.name}</option>)}
        </select>
        <select value={folderId === "" ? "all" : folderId} onChange={(e) => setFolderId(e.target.value === "all" ? "" : e.target.value)} aria-label="Drawing folder">
          <option value="all">All folders</option>
          <option value="none">Not in a folder</option>
          {folderPaths(folders).map((f) => <option key={f.id} value={f.id}>{f.path} ({f.drawings})</option>)}
        </select>
        {canMove && <button className="btn ghost" onClick={() => setManaging(true)}>Folders</button>}
        <span className="spacer" />
        {canMove && sel.size > 0 && <button className="btn primary" onClick={() => setMoving(true)}>Move {sel.size} to folder…</button>}
        {can("parts.link") && <button className="btn" onClick={() => setLinking(true)}>Link parts</button>}
        {can("drawings.deleteall") && <button className="btn ghost danger-text" onClick={() => setDeletingAll(true)}>Delete all…</button>}
        <span className="count">{rows?.length ?? 0} drawings</span>
        <PrintButton />
      </div>
      <nav className="crumbs no-print" aria-label="Drawing folder path">
        <button type="button" className={folderId === "" ? "here" : ""} onClick={() => setFolderId("")}>All drawings</button>
        {folderId && folderId !== "none" && crumbsFor(folders, folderId).map((c) => (
          <span key={c.id}><i>/</i><button type="button" className={c.id === folderId ? "here" : ""} onClick={() => setFolderId(c.id)}>{c.name}</button></span>
        ))}
        {folderId === "none" && <span><i>/</i><button type="button" className="here">Not in a folder</button></span>}
      </nav>
      <div className="df-layout">
      <aside className="df-tree no-print" aria-label="Drawing folders">
        <button type="button" className={`df-node${folderId === "" ? " on" : ""}`} onClick={() => setFolderId("")}>All drawings</button>
        <FolderBranch folders={folders} parentId={null} depth={0} current={folderId} open={openFolders} onToggle={(id) => setOpenFolders((s) => { const n = new Set(s); if (n.has(id)) n.delete(id); else n.add(id); return n; })} onPick={setFolderId} />
        <button type="button" className={`df-node${folderId === "none" ? " on" : ""}`} onClick={() => setFolderId("none")}>Not in a folder</button>
      </aside>
      <div className="df-main">
      {(() => {
        const parent = folderId && folderId !== "none" ? folderId : null;
        const kids = folderId === "none" ? [] : folders.filter((f) => (f.parentId ?? null) === parent).sort((a, b) => a.name.localeCompare(b.name, undefined, { sensitivity: "base" }));
        return kids.length > 0 && !q ? (
          <ul className="df-subfolders no-print">
            {kids.map((f) => <li key={f.id}><button type="button" onClick={() => setFolderId(f.id)}>📁 {f.name}</button> <span className="muted small">{f.drawings} drawing{f.drawings === 1 ? "" : "s"}</span></li>)}
          </ul>
        ) : null;
      })()}
      <div className={`dropzone ${dropping ? "drop" : ""}`}
        onDragOver={(e) => { if (can("drawings.add") && Array.from(e.dataTransfer.types).includes("Files")) { e.preventDefault(); setDropping(true); } }}
        onDragLeave={() => setDropping(false)} onDrop={onDrop}>
        {rows && rows.length > 0 && (
          <table className="grid-table">
            <thead><tr>{canMove && <th className="no-print"><input type="checkbox" aria-label="Pick all" checked={rows.length > 0 && rows.every((d) => sel.has(d.id))} onChange={(e) => setSel(e.target.checked ? new Set(rows.map((d) => d.id)) : new Set())} /></th>}<th>Drawing number</th><th>Title</th><th>Product line</th><th>Folder</th><th>Rev</th><th>Status</th><th>File</th><th className="num">Parts</th><th>Check-out</th></tr></thead>
            <tbody>
              {rows.map((d) => (
                <tr key={d.id} className={sel.has(d.id) ? "picked" : ""} onClick={() => navigate(`/engineering/drawings/${d.id}`)}>
                  {canMove && <td className="no-print" onClick={(e) => e.stopPropagation()}><input type="checkbox" aria-label={`Pick ${d.drawingNumber}`} checked={sel.has(d.id)} onChange={() => toggle(d.id)} /></td>}
                  <td className="strong mono"><Link to={`/engineering/drawings/${d.id}`}>{d.drawingNumber}</Link></td>
                  <td>{d.title}</td>
                  <td>{d.lineName ?? <span className="muted">—</span>}</td>
                  <td>{d.folderId ? (pathById.get(d.folderId) ?? d.folderName) : <span className="muted">—</span>}</td>
                  <td className="mono">{d.revision || <span className="muted">none</span>}</td>
                  <td><span className={`stat t-${statusTone(d.status)}`}>{d.status}</span></td>
                  <td className="mono small">{d.fileName}</td>
                  <td className="num mono">{d.parts}</td>
                  <td>{d.checkedOutByName && <span className="lock">Out · {d.checkedOutByName}</span>}</td>
                </tr>
              ))}
            </tbody>
          </table>
        )}
        {rows && rows.length === 0 && shouldListDrawings(q, folderId) && (
          <div className="drop-empty"><b>No drawings match</b>
            {can("drawings.add") && !q && <span>Drop drawing files or a whole folder here. You confirm each drawing number and revision before anything is saved.</span>}</div>
        )}
      </div>
      </div>
      </div>
      {picked && <DrawingImport items={picked} lines={lines} folders={folders} startLineId={lineId} startFolderId={folderId === "none" ? "" : folderId} onClose={() => setPicked(null)} onSaved={reload} />}
      {linking && <LinkByNumber title="Link parts to drawings" scope={{}} onClose={() => setLinking(false)} onSaved={load} />}
      {moving && <MoveToFolder ids={[...sel]} folders={folders} onClose={() => setMoving(false)} onSaved={() => { setMoving(false); setSel(new Set()); reload(); }} />}
      {managing && <ManageFolders folders={folders} onClose={() => setManaging(false)} onChanged={reload} />}
      {deletingAll && <DeleteAllDrawings lines={lines} folders={folders} lineId={lineId} folderId={folderId === "none" ? "" : folderId} onClose={() => setDeletingAll(false)} onDone={reload} />}
    </EngFrame>
  );
}

type Row = { item: Picked; number: string; revision: string; include: boolean };
type Result = { fileName: string; number: string; outcome: string; message: string | null };

/** The person confirms every drawing number and revision. The file name is kept exactly; revisions are never read from it. */

/** Folder path "Fuel Pump Drawings / All / JH-A116A", using each folder's own name exactly. */
export function folderPaths(folders: DrawingFolder[]): { id: string; path: string; drawings: number }[] {
  const byId = new Map(folders.map((f) => [f.id, f]));
  const pathOf = (f: DrawingFolder) => {
    const parts: string[] = [];
    let cur: DrawingFolder | undefined = f;
    const seen = new Set<string>();
    while (cur && !seen.has(cur.id)) { seen.add(cur.id); parts.unshift(cur.name); cur = cur.parentId ? byId.get(cur.parentId) : undefined; }
    return parts.join(" / ");
  };
  return folders.map((f) => ({ id: f.id, path: pathOf(f), drawings: f.drawings })).sort((a, b) => a.path.localeCompare(b.path, undefined, { sensitivity: "base" }));
}

function crumbsFor(folders: DrawingFolder[], id: string): { id: string; name: string }[] {
  const byId = new Map(folders.map((f) => [f.id, f]));
  const out: { id: string; name: string }[] = [];
  let cur = byId.get(id);
  const seen = new Set<string>();
  while (cur && !seen.has(cur.id)) { seen.add(cur.id); out.unshift({ id: cur.id, name: cur.name }); cur = cur.parentId ? byId.get(cur.parentId) : undefined; }
  return out;
}

function FolderBranch({ folders, parentId, depth, current, open, onToggle, onPick }: { folders: DrawingFolder[]; parentId: string | null; depth: number; current: string; open: Set<string>; onToggle: (id: string) => void; onPick: (id: string) => void }) {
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
          <button type="button" className={`df-node${current === f.id ? " on" : ""}`} onClick={() => { onPick(f.id); if (hasKids && !expanded) onToggle(f.id); }}>{f.name} <span className="muted small">({f.drawings})</span></button>
        </div>
        {hasKids && expanded && <FolderBranch folders={folders} parentId={f.id} depth={depth + 1} current={current} open={open} onToggle={onToggle} onPick={onPick} />}
      </div>
    );
  })}</>;
}

/** The product line and folder start as the ones the Drawings list is showing, so a folder's drawings go into that folder. */
function DrawingImport({ items, lines, folders, startLineId, startFolderId, onClose, onSaved }: { items: Picked[]; lines: Line[]; folders: DrawingFolder[]; startLineId: string; startFolderId: string; onClose: () => void; onSaved: () => void }) {
  const [rows, setRows] = useState<Row[]>(() => items.map((item) => ({ item, number: numberFromFileName(item.file.name), revision: "", include: true })));
  const [lineId, setLineId] = useState(startLineId);
  const [folderId, setFolderId] = useState(startFolderId);
  const [status, setStatus] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [results, setResults] = useState<Result[] | null>(null);
  const set = (i: number, patch: Partial<Row>) => setRows((r) => r.map((x, j) => (j === i ? { ...x, ...patch } : x)));
  const chosen = rows.filter((r) => r.include);

  const [sent, setSent] = useState(0);
  // A big folder goes up a few files at a time, so one slow or failed upload doesn't lose the rest. What was saved stays saved.
  const send = async () => {
    setBusy(true); setError(""); setSent(0);
    const all: Result[] = [];
    try {
      for (let i = 0; i < chosen.length;) {
        const form = new FormData();
        form.append("status", status);
        if (lineId) form.append("lineId", lineId);
        if (folderId) form.append("folderId", folderId);
        let bytes = 0, n = 0;
        for (; i < chosen.length && n < 25 && (n === 0 || bytes + chosen[i].item.file.size <= 40 * 1024 * 1024); i++, n++) {
          const r = chosen[i];
          form.append("files", r.item.file, r.item.file.name); form.append("numbers", r.number); form.append("revisions", r.revision);
          bytes += r.item.file.size;
        }
        const res = await upload<{ added: number; results: Result[] }>("/api/eng/drawings/import", form);
        all.push(...res.results);
        setSent(i);
      }
    } catch (e) { setError(`${(e as Error).message}${all.length ? ` (${all.filter((r) => r.outcome === "created").length} drawings were saved before this; run the import again for the rest — saved numbers are reported as taken)` : ""}`); }
    if (all.length) { setResults(all); onSaved(); }
    setBusy(false);
  };

  if (results) {
    return (
      <Modal title={`${results.filter((r) => r.outcome === "created").length} of ${results.length} drawings added`} onClose={onClose} wide>
        {error && <div className="error">{error}</div>}
        <ul className="results-list">{results.map((r, i) => (
          <li key={i} className={`r-${r.outcome === "created" ? "created" : r.outcome === "conflict" ? "conflict" : "invalid"}`}>
            <span className="r-tag">{r.outcome === "created" ? "Added" : r.outcome === "conflict" ? "Number taken" : "Not added"}</span>
            <span className="mono b">{r.number}</span><span className="mono small">{r.fileName}</span>{r.message && <span className="r-msg">{r.message}</span>}
          </li>))}</ul>
      </Modal>
    );
  }
  return (
    <Modal title={`Import ${items.length} drawing ${items.length === 1 ? "file" : "files"}`} onClose={onClose} wide
      actions={<button className="rb primary" disabled={busy || !status || chosen.length === 0 || chosen.some((r) => !r.number.trim())} onClick={send}>{busy ? `Saving… ${sent} of ${chosen.length}` : `Add ${chosen.length} drawings`}</button>}>
      {error && <div className="error">{error}</div>}
      <p className="muted">Each drawing number starts as the file name without its extension. Check it and change it if needed. Type the revision if you know it; it is never taken from the file name. Files are kept exactly as they are.</p>
      <div className="fields row">
        <label>Status of these drawings<select value={status} onChange={(e) => setStatus(e.target.value)}><option value="">Pick one…</option>{REV_STATUSES.map((s) => <option key={s}>{s}</option>)}</select></label>
        <label>Product line <small>optional</small><select value={lineId} onChange={(e) => setLineId(e.target.value)}><option value="">None</option>{lines.map((l) => <option key={l.id} value={l.id}>{l.name}</option>)}</select></label>
        <label>Folder <small>optional</small><select value={folderId} onChange={(e) => setFolderId(e.target.value)}><option value="">Not in a folder</option>{folderPaths(folders).map((f) => <option key={f.id} value={f.id}>{f.path}</option>)}</select></label>
      </div>
      <div className="sheet-scroll short">
        <table className="sheet edit">
          <thead><tr><th /><th>File (kept as is)</th><th>Drawing number</th><th>Revision</th></tr></thead>
          <tbody>{rows.map((r, i) => (
            <tr key={i} className={r.include ? "" : "off"}>
              <th><input type="checkbox" checked={r.include} onChange={(e) => set(i, { include: e.target.checked })} /></th>
              <td className="mono">{r.item.path}</td>
              <td><input value={r.number} onChange={(e) => set(i, { number: e.target.value })} /></td>
              <td><input value={r.revision} placeholder="—" onChange={(e) => set(i, { revision: e.target.value })} className="rev-in" /></td>
            </tr>))}</tbody>
        </table>
      </div>
    </Modal>
  );
}

/** Move picked drawings into a folder. Drawing numbers, revisions and files stay exactly as they are. */
export function MoveToFolder({ ids, folders, current, onClose, onSaved }: { ids: string[]; folders: DrawingFolder[]; current?: string | null; onClose: () => void; onSaved: () => void }) {
  const [target, setTarget] = useState(current ?? "");
  const [newName, setNewName] = useState("");
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  const move = async () => {
    setBusy(true);
    try {
      let folderId: string | null = target === "new" ? null : target || null;
      if (target === "new") folderId = (await api<{ id: string }>("/api/eng/drawings/folders", { method: "POST", body: { name: newName } })).id;
      await api("/api/eng/drawings/move", { method: "POST", body: { drawingIds: ids, folderId } });
      onSaved();
    } catch (e) { setError((e as Error).message); }
    setBusy(false);
  };
  return (
    <Modal title={`Move ${ids.length} drawing${ids.length === 1 ? "" : "s"} to a folder`} onClose={onClose}
      actions={<button className="rb primary" disabled={busy || (target === "new" && !newName.trim())} onClick={move}>{busy ? "Moving…" : "Move"}</button>}>
      {error && <div className="error">{error}</div>}
      <label>Folder<select value={target} onChange={(e) => setTarget(e.target.value)}>
        <option value="">No folder</option>
        {folderPaths(folders).map((f) => <option key={f.id} value={f.id}>{f.path}</option>)}
        <option value="new">+ New folder…</option>
      </select></label>
      {target === "new" && <label>New folder name <small>saved exactly as typed</small><input value={newName} autoFocus onChange={(e) => setNewName(e.target.value)} /></label>}
      <p className="hint">Only the folder changes. Drawing numbers, revisions, files and part links stay as they are.</p>
    </Modal>
  );
}

function ManageFolders({ folders, onClose, onChanged }: { folders: DrawingFolder[]; onClose: () => void; onChanged: () => void }) {
  const [name, setName] = useState("");
  const [edit, setEdit] = useState<{ id: string; name: string } | null>(null);
  const [error, setError] = useState("");
  const act = async (fn: () => Promise<unknown>) => { try { await fn(); setError(""); onChanged(); } catch (e) { setError((e as Error).message); } };
  return (
    <Modal title="Drawing folders" onClose={onClose}>
      {error && <div className="error">{error}</div>}
      <div className="inline-add"><input placeholder="New folder name" value={name} onChange={(e) => setName(e.target.value)} />
        <button className="btn primary" disabled={!name.trim()} onClick={() => act(async () => { await api("/api/eng/drawings/folders", { method: "POST", body: { name } }); setName(""); })}>Add</button></div>
      <ul className="folder-list">{folders.map((f) => (
        <li key={f.id}>
          {edit?.id === f.id ? <input value={edit.name} autoFocus onChange={(e) => setEdit({ ...edit, name: e.target.value })} /> : <b>{f.name}</b>}
          <span className="muted small">{f.drawings} drawing{f.drawings === 1 ? "" : "s"}</span>
          {edit?.id === f.id
            ? <button className="btn" onClick={() => act(async () => { await api(`/api/eng/drawings/folders/${f.id}`, { method: "PUT", body: { name: edit.name } }); setEdit(null); })}>Save</button>
            : <button className="btn ghost" onClick={() => setEdit({ id: f.id, name: f.name })}>Rename</button>}
          <button className="btn ghost danger-text" disabled={f.drawings > 0} title={f.drawings > 0 ? "Move its drawings out first." : undefined} onClick={() => act(() => api(`/api/eng/drawings/folders/${f.id}`, { method: "DELETE" }))}>Delete</button>
        </li>))}
        {folders.length === 0 && <li className="muted">No drawing folders yet.</li>}
      </ul>
    </Modal>
  );
}

type DeletePreview = { drawings: number; revisions: number; partLinks: number; checkedOut: number; workOrders: number };

/** Delete all: pick a product line or folder, see what goes, then type the exact count. */
function DeleteAllDrawings({ lines, folders, lineId, folderId, onClose, onDone }: { lines: Line[]; folders: DrawingFolder[]; lineId: string; folderId: string; onClose: () => void; onDone: () => void }) {
  const [scope, setScope] = useState(folderId ? `f:${folderId}` : lineId ? `l:${lineId}` : "");
  const [preview, setPreview] = useState<DeletePreview | null>(null);
  const [typed, setTyped] = useState("");
  const [error, setError] = useState("");
  const [done, setDone] = useState<number | null>(null);
  const body = () => (scope.startsWith("f:") ? { folderId: scope.slice(2) } : { lineId: scope.slice(2) });
  useEffect(() => {
    setPreview(null); setTyped("");
    if (scope) api<DeletePreview>("/api/eng/drawings/delete-all/preview", { method: "POST", body: body() }).then(setPreview).catch((e) => setError(e.message));
  // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [scope]);
  const go = async () => {
    try { const r = await api<{ deleted: number }>("/api/eng/drawings/delete-all", { method: "POST", body: { ...body(), confirm: typed } }); setDone(r.deleted); onDone(); }
    catch (e) { setError((e as Error).message); }
  };
  if (done !== null) return <Modal title={`Deleted ${done} drawings`} onClose={onClose}><p>They're gone, with their revisions and markups. Other drawings weren't touched.</p></Modal>;
  return (
    <Modal title="Delete all drawings in…" onClose={onClose}
      actions={<button className="rb danger solid" disabled={!preview || preview.drawings === 0 || preview.checkedOut > 0 || typed.trim() !== String(preview.drawings)} onClick={go}>Delete {preview?.drawings ?? ""} drawings</button>}>
      {error && <div className="error">{error}</div>}
      <label>Which drawings<select value={scope} onChange={(e) => setScope(e.target.value)}>
        <option value="">Pick a product line or folder…</option>
        <optgroup label="Product line">{lines.map((l) => <option key={l.id} value={`l:${l.id}`}>{l.name}</option>)}</optgroup>
        <optgroup label="Drawing folder">{folders.map((f) => <option key={f.id} value={`f:${f.id}`}>{f.name}</option>)}</optgroup>
      </select></label>
      {preview && (
        <>
          <ul className="del-preview">
            <li><b className="mono">{preview.drawings}</b> drawings, with <b className="mono">{preview.revisions}</b> revisions and their files</li>
            <li><b className="mono">{preview.partLinks}</b> part links are removed (the parts stay)</li>
            <li><b className="mono">{preview.workOrders}</b> work orders keep the drawing number and revision they recorded</li>
            {preview.checkedOut > 0 && <li className="danger-text"><b className="mono">{preview.checkedOut}</b> are checked out. Check them in first.</li>}
          </ul>
          {preview.drawings > 0 && <label>Type <b className="mono">{preview.drawings}</b> to confirm<input className="mono" value={typed} onChange={(e) => setTyped(e.target.value)} /></label>}
          <p className="hint">This can't be undone. No other drawing's name, number or revision is changed.</p>
        </>
      )}
    </Modal>
  );
}

type OldLink = { partId: string; partNumber: string; oldDrawingId: string; oldNumber: string; newDrawingId: string | null; newNumber: string | null };

/**
 * Parts whose only drawing is marked OLD, so work orders for them would offer an old drawing.
 * It only lists them. Re-pointing a part is one click and never changes a revision or a number.
 */
function OldLinksNotice({ onChanged }: { onChanged: () => void }) {
  const { can } = useAuth();
  const [rows, setRows] = useState<OldLink[]>([]);
  const [error, setError] = useState("");
  const [busy, setBusy] = useState("");
  const load = useCallback(() => api<OldLink[]>("/api/eng/drawings/old-links").then(setRows).catch(() => setRows([])), []);
  useEffect(() => { load(); }, [load]);
  if (rows.length === 0) return null;
  const repoint = async (r: OldLink) => {
    if (!r.newDrawingId) return;
    setBusy(r.partId); setError("");
    try {
      await api(`/api/eng/parts/${r.partId}/link`, { method: "PUT", body: { drawingId: r.newDrawingId, add: false } });
      await load(); onChanged();
    } catch (e) { setError((e as Error).message); } finally { setBusy(""); }
  };
  return (
    <details className="old-links no-print">
      <summary>{rows.length} {rows.length === 1 ? "part is" : "parts are"} linked only to an OLD drawing</summary>
      {error && <div className="error">{error}</div>}
      <table className="grid-table">
        <thead><tr><th>Part</th><th>Linked drawing</th><th>Current drawing with the same number</th><th /></tr></thead>
        <tbody>{rows.map((r) => (
          <tr key={r.partId}>
            <td className="strong mono"><Link to={`/engineering/parts/${r.partId}`}>{r.partNumber}</Link></td>
            <td className="mono"><Link to={`/engineering/drawings/${r.oldDrawingId}`}>{r.oldNumber}</Link></td>
            <td className="mono">{r.newDrawingId ? <Link to={`/engineering/drawings/${r.newDrawingId}`}>{r.newNumber}</Link> : <span className="muted">None found. Link one from the part.</span>}</td>
            <td>{can("parts.link") && r.newDrawingId && <button className="mini" disabled={busy === r.partId} onClick={() => repoint(r)}>{busy === r.partId ? "Linking…" : "Link to current"}</button>}</td>
          </tr>))}</tbody>
      </table>
    </details>
  );
}
