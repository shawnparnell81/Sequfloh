import { useCallback, useEffect, useRef, useState, type DragEvent } from "react";
import { Link, useNavigate, useParams } from "react-router-dom";
import { api, ApiError, upload, type Browse, type FolderPath, type UploadResult } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import { useTabTitle } from "../../lib/tabsContext";
import { Hero } from "../../components/Hero";
import { PrintButton, RecordBar } from "../../components/RecordBar";
import { fmtDate } from "../admin/AdminFrame";
import { fmtSize, fromDrop, fromInput, isOutsideDrag, kindName, MOVE_TYPE, sendInPieces, typeBadge, type Picked } from "../../lib/files";
import { UploadResults } from "./UploadResults";
import { useImportsOn } from "../../lib/imports";
import { accountPrefs, orderByKey, patchAccountPrefs, useAccountPrefs } from "../../lib/userPrefs";
import { moveRail } from "../../lib/stations";

type Move = { kind: "file" | "folder"; id: string; name: string };

export function Explorer() {
  const { id } = useParams();
  const folderId = id ?? null;
  const navigate = useNavigate();
  const { can } = useAuth();
  const importsOn = useImportsOn();
  const prefs = useAccountPrefs();
  const parentKey = folderId ?? "root";
  const [data, setData] = useState<Browse | null>(null);
  const [error, setError] = useState("");
  const [busy, setBusy] = useState("");
  const [results, setResults] = useState<UploadResult[] | null>(null);
  const [pending, setPending] = useState<Map<string, Picked>>(new Map());
  const [dropTarget, setDropTarget] = useState<string | null>(null); // "here", a folder id, or "crumb:<id|root>"
  const [newFolder, setNewFolder] = useState<string | null>(null);
  const [editing, setEditing] = useState(false);
  const [draftName, setDraftName] = useState("");
  const [draftParent, setDraftParent] = useState<string>("");
  const [allFolders, setAllFolders] = useState<FolderPath[]>([]);
  const filesInput = useRef<HTMLInputElement>(null);
  const folderInput = useRef<HTMLInputElement>(null);
  const zipInput = useRef<HTMLInputElement>(null);

  const title = data?.folder?.name ?? "Files";
  useTabTitle(data ? title : undefined);

  const [archived, setArchived] = useState(false);
  const load = useCallback(() => {
    const q = new URLSearchParams({ ...(folderId && { folderId }), ...(archived && { archived: "true" }) }).toString();
    return api<Browse>(`/api/files/browse${q ? `?${q}` : ""}`).then((d) => { setData(archived ? { ...d, folders: [] } : d); setError(""); }).catch((e) => setError(e.message));
  }, [folderId, archived]);
  useEffect(() => { setArchived(false); }, [folderId]);
  useEffect(() => { setData(null); setEditing(false); setResults(null); load(); }, [load]);

  const fileName = (path: string) => path.split("/").pop() || path;
  const send = async (items: Picked[], mode: "new" | "version", into: string | null = folderId) => {
    if (items.length === 0) return;
    const label = mode === "version" ? "Saving new versions" : `Uploading ${items.length} ${items.length === 1 ? "file" : "files"}`;
    setBusy(`${label}…`);
    // Sent in smaller requests: one request for a whole large folder can be cut off on the way, which the browser reports as "Failed to fetch".
    // A stuck or unreadable file is named on its own; a failed piece is split and retried, so the rest of the folder always goes up.
    const all = await sendInPieces<Picked, UploadResult>(items, {
      progress: (done, total) => setBusy(`${label}… ${done} of ${total} done`),
      send: async (piece) => {
        const form = new FormData();
        if (into) form.append("folderId", into);
        form.append("mode", mode);
        for (const it of piece) { form.append("files", it.file, fileName(it.path)); form.append("paths", it.path); }
        const stop = new AbortController();
        const timer = setTimeout(() => stop.abort(), 15 * 60 * 1000);
        try { return (await upload<{ results: UploadResult[] }>("/api/files/upload", form, stop.signal)).results; }
        catch (e) { throw e instanceof ApiError ? Object.assign(new Error(e.message), { status: e.status }) : new Error(stop.signal.aborted ? "It took too long to send" : (e as Error).message); }
        finally { clearTimeout(timer); }
      },
      fail: (it, why) => ({ path: it.path, outcome: "invalid", message: why === "unreadable"
        ? "Your computer wouldn't let the browser read this file. Close it if it's open in another program (or make it available offline), then upload the folder again."
        : `Not uploaded (${why}). Upload the folder again; files that already made it show as "Name taken" and aren't copied twice.` }),
    });
    const keep = new Map(mode === "new" ? [] : pending);
    items.forEach((it) => keep.set(it.path, it));
    for (const x of all) if (x.outcome !== "conflict") keep.delete(x.path);
    setPending(keep);
    setResults((prev) => (mode === "version" && prev ? [...prev.filter((p) => !all.some((x) => x.path === p.path)), ...all] : all));
    try { await load(); } catch (e) { setError((e as Error).message); }
    setBusy("");
  };

  const importZip = async (file: File | undefined) => {
    if (!file) return;
    setBusy(`Importing ${file.name}…`);
    try {
      const form = new FormData();
      form.append("file", file);
      if (folderId) form.append("folderId", folderId);
      const r = await upload<{ results: UploadResult[] }>("/api/files/import", form);
      setPending(new Map());
      setResults(r.results);
      await load();
    } catch (e) { setError((e as Error).message); }
    setBusy("");
  };

  const move = async (m: Move, to: string | null) => {
    if (m.kind === "folder" && m.id === to) return;
    try {
      if (m.kind === "file") await api(`/api/files/${m.id}`, { method: "PUT", body: { name: m.name, folderId: to } });
      else await api(`/api/files/folders/${m.id}`, { method: "PUT", body: { name: m.name, parentId: to } });
      await load();
    } catch (e) { setError((e as Error).message); }
  };

  // One handler for every drop target: outside files upload into it, dragged rows move into it.
  const dropProps = (key: string, to: string | null) => ({
    onDragOver: (e: DragEvent) => {
      const outside = isOutsideDrag(e.dataTransfer);
      if (outside ? !can("files.upload") : !(e.dataTransfer.types.includes(MOVE_TYPE) && can("files.edit"))) return;
      e.preventDefault(); e.stopPropagation();
      e.dataTransfer.dropEffect = outside ? "copy" : "move";
      setDropTarget(key);
    },
    onDragLeave: (e: DragEvent) => { e.stopPropagation(); setDropTarget((t) => (t === key ? null : t)); },
    onDrop: async (e: DragEvent) => {
      e.preventDefault(); e.stopPropagation();
      setDropTarget(null);
      const raw = e.dataTransfer.getData(MOVE_TYPE);
      if (raw) { await move(JSON.parse(raw) as Move, to); return; }
      if (isOutsideDrag(e.dataTransfer)) await send(await fromDrop(e.dataTransfer), "new", to);
    },
  });

  const dragRow = (m: Move) => ({
    draggable: can("files.edit"),
    onDragStart: (e: DragEvent) => { e.dataTransfer.setData(MOVE_TYPE, JSON.stringify(m)); e.dataTransfer.effectAllowed = "move"; },
  });

  const startEdit = async () => {
    if (!data?.folder) return;
    setDraftName(data.folder.name);
    setDraftParent(data.folder.parentId ?? "");
    setEditing(true);
    api<FolderPath[]>("/api/files/folders").then(setAllFolders).catch(() => setAllFolders([]));
  };
  const saveFolder = async () => {
    try {
      await api(`/api/files/folders/${folderId}`, { method: "PUT", body: { name: draftName, parentId: draftParent || null } });
      setEditing(false);
      await load();
    } catch (e) { setError((e as Error).message); }
  };
  const deleteFolder = async () => {
    try {
      await api(`/api/files/folders/${folderId}`, { method: "DELETE" });
      navigate(data?.folder?.parentId ? `/files/folder/${data.folder.parentId}` : "/files");
    } catch (e) { setError((e as Error).message); }
  };
  const createFolder = async () => {
    if (newFolder === null) return;
    try {
      await api("/api/files/folders", { method: "POST", body: { parentId: folderId, name: newFolder } });
      setNewFolder(null);
      await load();
    } catch (e) { setError((e as Error).message); }
  };

  const folders = data ? orderByKey(data.folders, (f) => f.id, prefs.folderOrder?.[parentKey]) : [];
  const moveFolder = (id: string, dir: -1 | 1) => {
    const ids = moveRail(folders.map((f) => f.id), id, dir);
    const next = { ...(accountPrefs().folderOrder ?? {}), [parentKey]: ids };
    void patchAccountPrefs({ folderOrder: next });
  };
  const empty = data && data.folders.length === 0 && data.files.length === 0;
  const total = data ? data.folders.length + data.files.length : 0;

  return (
    <>
      <Hero title={folderId ? title : "File Room"} kicker={folderId ? "Folder" : "Files"}
        actions={
          <>
            {can("files.upload") && <button className="btn primary" onClick={() => filesInput.current?.click()}>Upload files</button>}
            {can("files.upload") && <button className="btn dark" onClick={() => folderInput.current?.click()}>Upload folder</button>}
          </>
        }>
        <p className="hero-sub">Names are exactly what you give them. Same name in a folder? You choose: new version or skip.</p>
      </Hero>

      <input ref={filesInput} type="file" multiple hidden onChange={(e) => { send(fromInput(e.target.files), "new"); e.target.value = ""; }} />
      <input ref={folderInput} type="file" hidden multiple {...{ webkitdirectory: "", directory: "" }} onChange={(e) => { send(fromInput(e.target.files), "new"); e.target.value = ""; }} />
      <input ref={zipInput} type="file" accept=".zip" hidden onChange={(e) => { importZip(e.target.files?.[0]); e.target.value = ""; }} />

      <section className="content wide print-area">
        <nav className="crumbs" aria-label="Folder path">
          <Link to="/files" className={dropTarget === "crumb:root" ? "drop" : ""} {...dropProps("crumb:root", null)}>All files</Link>
          {data?.breadcrumb.map((c) => (
            <span key={c.id}>
              <i>/</i>
              <Link to={`/files/folder/${c.id}`} className={dropTarget === `crumb:${c.id}` ? "drop" : ""} {...dropProps(`crumb:${c.id}`, c.id)}>{c.name}</Link>
            </span>
          ))}
        </nav>

        <div className="explorer-tools no-print">
          {can("files.upload") && <button className="btn" onClick={() => setNewFolder("")}>+ New folder</button>}
          {can("files.upload") && importsOn && <button className="btn" onClick={() => zipInput.current?.click()}>Import zip</button>}
          <a className="btn" href={`/api/files/export${folderId ? `?folderId=${folderId}` : ""}`}>Export {folderId ? "folder" : "all"} as zip</a>
          {(archived || !!data?.archivedHere) && (
            <button className={`btn ${archived ? "dark" : "ghost"}`} onClick={() => setArchived(!archived)}>{archived ? "← Back to files" : `Archived here · ${data?.archivedHere}`}</button>
          )}
          <span className="spacer" />
          <span className="count">{archived ? "Archived: " : ""}{total} {total === 1 ? "item" : "items"}</span>
          <PrintButton />
        </div>

        {folderId && data?.folder && (
          <div className="folder-bar no-print">
            <RecordBar editing={editing} canEdit={can("files.edit")} canDelete={can("files.delete")} saving={false}
              onEdit={startEdit} onSave={saveFolder} onCancel={() => (editing ? setEditing(false) : navigate(data.folder?.parentId ? `/files/folder/${data.folder.parentId}` : "/files"))}
              onDelete={deleteFolder} recordName={`folder "${data.folder.name}" and everything in it`} />
            {editing && (
              <div className="inline-edit">
                <label>Folder name<input value={draftName} onChange={(e) => setDraftName(e.target.value)} autoFocus /></label>
                <label>Inside
                  <select value={draftParent} onChange={(e) => setDraftParent(e.target.value)}>
                    <option value="">All files (top level)</option>
                    {allFolders.filter((f) => f.id !== folderId).map((f) => <option key={f.id} value={f.id}>{f.path}</option>)}
                  </select>
                </label>
              </div>
            )}
          </div>
        )}

        {error && <div className="error">{error}</div>}
        {busy && <div className="busy">{busy}</div>}
        {results && <UploadResults results={results} pending={pending} onVersion={(items) => send(items, "version")} onClose={() => { setResults(null); setPending(new Map()); }} />}

        <div className={`dropzone ${dropTarget === "here" ? "drop" : ""}`} {...dropProps("here", folderId)}>
          {data && !empty && (
            <table className="grid-table files-table">
              <thead><tr><th>Name</th><th>Type</th><th className="num">Size</th><th className="num">Ver</th><th>Updated</th><th>Status</th></tr></thead>
              <tbody>
                {folders.map((f, i) => (
                  <tr key={f.id} className={dropTarget === f.id ? "drop" : ""} onClick={() => navigate(`/files/folder/${f.id}`)}
                    {...dragRow({ kind: "folder", id: f.id, name: f.name })} {...dropProps(f.id, f.id)}>
                    <td className="strong"><span className="fname"><span className="ftype folder">DIR</span><Link to={`/files/folder/${f.id}`}>{f.name}</Link>
                      <span className="moves no-print" onClick={(e) => e.stopPropagation()}>
                        <button type="button" className="btn ghost" aria-label={`Move ${f.name} up`} disabled={i === 0} onClick={() => moveFolder(f.id, -1)}>Up</button>
                        <button type="button" className="btn ghost" aria-label={`Move ${f.name} down`} disabled={i === folders.length - 1} onClick={() => moveFolder(f.id, 1)}>Down</button>
                      </span>
                    </span></td>
                    <td>Folder</td>
                    <td className="num mono nowrap">{f.items} {f.items === 1 ? "item" : "items"}</td>
                    <td />
                    <td className="nowrap">{fmtDate(f.updatedAt)}</td>
                    <td />
                  </tr>
                ))}
                {data.files.map((f) => {
                  const b = typeBadge(f.extension);
                  return (
                    <tr key={f.id} onClick={() => navigate(`/files/file/${f.id}`)} {...dragRow({ kind: "file", id: f.id, name: f.name })}>
                      <td className="strong"><span className="fname"><span className={`ftype ${b.tone}`}>{b.label}</span><Link to={`/files/file/${f.id}`}>{f.name}</Link></span></td>
                      <td>{kindName(f.extension)}</td>
                      <td className="num mono nowrap">{fmtSize(f.size)}</td>
                      <td className="num mono">v{f.version}</td>
                      <td className="nowrap">{fmtDate(f.updatedAt)}{f.updatedByName && <small className="by"> · {f.updatedByName}</small>}</td>
                      <td>{f.archivedAt ? <span className="lock">Archived · {f.archivedByName}</span> : f.checkedOutByName ? <span className="lock">Out · {f.checkedOutByName}</span> : <span className="state ok">In</span>}</td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          )}
          {empty && (
            <div className="drop-empty">
              <b>{can("files.upload") ? "Drop files or whole folders here" : "This folder is empty"}</b>
              {can("files.upload") && <span>or use Upload files, Upload folder or Import zip. Excel, Word, PDF, CSV and anything else.</span>}
            </div>
          )}
          {data && !empty && can("files.upload") && <div className="drop-hint no-print">Drop files or folders anywhere here to upload · drag a row onto a folder or the path above to move it</div>}
        </div>
      </section>

      {newFolder !== null && (
        <div className="modal-back" onClick={() => setNewFolder(null)}>
          <form className="modal" onClick={(e) => e.stopPropagation()} onSubmit={(e) => { e.preventDefault(); createFolder(); }}>
            <h2>New folder</h2>
            <label>Folder name<input value={newFolder} onChange={(e) => setNewFolder(e.target.value)} autoFocus /></label>
            <div className="modal-actions">
              <button type="button" className="rb" onClick={() => setNewFolder(null)}>Cancel</button>
              <button className="rb primary" disabled={!newFolder.trim()}>Create</button>
            </div>
          </form>
        </div>
      )}
    </>
  );
}
