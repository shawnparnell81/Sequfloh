import { useCallback, useEffect, useRef, useState } from "react";
import { Link, useNavigate, useParams } from "react-router-dom";
import { api, upload, type Crumb, type FileRec, type FolderPath, type VersionRec } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import { useTabTitle } from "../../lib/tabsContext";
import { RecordBar } from "../../components/RecordBar";
import { ShareDialog } from "../../components/ShareDialog";
import { fmtDate } from "../admin/AdminFrame";
import { editable, fmtSize, kindName, typeBadge } from "../../lib/files";
import { Preview } from "./Preview";
import { EditApproval } from "../../components/EditApproval";
import { ChangeHistory } from "../../components/ChangeHistory";
import { ViewWord } from "../../components/ViewWord";

type Detail = { file: FileRec; versions: VersionRec[]; breadcrumb: Crumb[] };

export function FileRecord() {
  const { id } = useParams();
  const navigate = useNavigate();
  const { can, state } = useAuth();
  const meId = state.status === "signedIn" ? state.me.id : "";
  const [d, setD] = useState<Detail | null>(null);
  const [error, setError] = useState("");
  const [editing, setEditing] = useState(false);
  const [name, setName] = useState("");
  const [folder, setFolder] = useState("");
  const [folders, setFolders] = useState<FolderPath[]>([]);
  const [saving, setSaving] = useState(false);
  const [shown, setShown] = useState<number | null>(null);
  const [checkin, setCheckin] = useState<{ file: File | null; note: string } | null>(null);
  const [docServer, setDocServer] = useState<boolean | null>(null);
  const [dragOver, setDragOver] = useState(false);
  const [sharing, setSharing] = useState(false);
  const versionInput = useRef<HTMLInputElement>(null);

  useTabTitle(d?.file.name);
  const load = useCallback(() => api<Detail>(`/api/files/${id}`).then((x) => { setD(x); setError(""); }).catch((e) => setError(e.message)), [id]);
  useEffect(() => { load(); }, [load]);
  useEffect(() => { api<{ documentServer: { configured: boolean } }>("/api/config").then((c) => setDocServer(c.documentServer.configured)).catch(() => setDocServer(false)); }, []);

  if (!d) return <section className="content">{error ? <div className="error">{error}</div> : null}</section>;
  const f = d.file;
  const b = typeBadge(f.extension);
  const master = !!f.isMasterFile;
  const locked = !!f.locked;
  const mine = !master && f.checkedOutById === meId;
  const lockedByOther = !master && !!f.checkedOutById && !mine;
  const view = shown ?? f.version;
  const back = () => navigate(f.folderId ? `/files/folder/${f.folderId}` : "/files");

  const act = async (fn: () => Promise<unknown>) => { try { await fn(); await load(); } catch (e) { setError((e as Error).message); } };
  const startEdit = () => {
    setName(f.name); setFolder(f.folderId ?? ""); setEditing(true);
    api<FolderPath[]>("/api/files/folders").then(setFolders).catch(() => setFolders([]));
  };
  const save = async () => {
    setSaving(true);
    await act(async () => { await api(`/api/files/${f.id}`, { method: "PUT", body: { name, folderId: folder || null } }); setEditing(false); });
    setSaving(false);
  };
  const newVersion = (file: File | undefined) => file && act(async () => {
    const form = new FormData(); form.append("file", file);
    await upload(`/api/files/${f.id}/versions`, form);
    setShown(null);
  });
  const doCheckin = () => checkin && act(async () => {
    const form = new FormData();
    if (checkin.file) form.append("file", checkin.file);
    if (checkin.note) form.append("note", checkin.note);
    await upload(`/api/files/${f.id}/checkin`, form);
    setCheckin(null); setShown(null);
  });

  return (
    <section className="content wide">
      <nav className="crumbs no-print" aria-label="Folder path">
        <Link to="/files">All files</Link>
        {d.breadcrumb.map((c) => <span key={c.id}><i>/</i><Link to={`/files/folder/${c.id}`}>{c.name}</Link></span>)}
      </nav>
      {error && <div className="error">{error}</div>}
      {f.archivedAt && <div className="banner cancel">Archived by {f.archivedByName} · {fmtDate(f.archivedAt)}. It's kept with every version but left out of the folder, search and folder exports until it's restored.</div>}

      <div className="file-layout">
        <article className={`record file-card print-area ${dragOver ? "drop" : ""}`}
          onDragOver={(e) => { if (can("files.upload") && !locked && !lockedByOther && Array.from(e.dataTransfer.types).includes("Files")) { e.preventDefault(); setDragOver(true); } }}
          onDragLeave={() => setDragOver(false)}
          onDrop={(e) => { e.preventDefault(); setDragOver(false); newVersion(e.dataTransfer.files[0]); }}>
          <div className="record-head">
            <div>
              <div className="record-kind"><span className={`ftype ${b.tone}`}>{b.label}</span> File · version {f.version} {f.archivedAt && <span className="pstat s-cancelled">Archived</span>}</div>
              <h1 className="record-title file-name">{f.name}</h1>
            </div>
            <RecordBar locked={locked} editing={editing} saving={saving} canEdit={can("files.edit") && !lockedByOther} canDelete={can("files.delete") && !lockedByOther}
              onEdit={startEdit} onSave={save} onCancel={() => (editing ? setEditing(false) : back())}
              onDelete={async () => { try { await api(`/api/files/${f.id}`, { method: "DELETE" }); back(); } catch (e) { setError((e as Error).message); } }}
              recordName={`"${f.name}" and all its versions`} />
          </div>

          {editing ? (
            <div className="fields">
              <label>File name <small>Saved exactly as typed. The system never renames files.</small><input value={name} onChange={(e) => setName(e.target.value)} autoFocus /></label>
              <label>Folder
                <select value={folder} onChange={(e) => setFolder(e.target.value)}>
                  <option value="">All files (top level)</option>
                  {folders.map((x) => <option key={x.id} value={x.id}>{x.path}</option>)}
                </select>
              </label>
            </div>
          ) : (
            <dl className="props">
              <dt>Folder</dt><dd>{d.breadcrumb.length ? d.breadcrumb.map((c) => c.name).join(" / ") : "All files"}</dd>
              <dt>Size</dt><dd className="mono">{fmtSize(f.size)}</dd>
              <dt>Type</dt><dd>{kindName(f.extension)} <small className="mono by">{f.contentType}</small></dd>
              <dt>Added</dt><dd>{fmtDate(f.createdAt)}{f.createdByName && ` · ${f.createdByName}`}</dd>
              <dt>Last change</dt><dd>{fmtDate(f.updatedAt)}{f.updatedByName && ` · ${f.updatedByName}`}</dd>
              <dt>Check-out</dt>
              <dd>{f.checkedOutByName ? <span className="lock">Checked out by {mine ? "you" : f.checkedOutByName} · {fmtDate(f.checkedOutAt!)}</span> : <span className="state ok">Checked in</span>}</dd>
            </dl>
          )}

          <div className="file-actions no-print">
            <a className="btn primary" href={`/api/files/${f.id}/download`}>Download</a>
            <ViewWord name={f.name} to={`/files/file/${f.id}/edit?view=1`} />
            {editable(f.extension) && (
              <button className="btn dark" disabled={!docServer} onClick={() => navigate(`/files/file/${f.id}/edit`)}
                title={docServer ? undefined : "The document server isn't set up yet. Admin connects it in settings."}>
                Open in editor{docServer === false && " · not configured"}
              </button>
            )}
            <EditApproval area="policies-procedures" fileId={f.id} name={f.name} />
            {can("files.upload") && !master && !locked && !f.checkedOutById && <button className="btn" onClick={() => act(() => api(`/api/files/${f.id}/checkout`, { method: "POST" }))}>Check out</button>}
            {mine && <button className="btn" onClick={() => setCheckin({ file: null, note: "" })}>Check in</button>}
            {(mine || (lockedByOther && can("files.release"))) && (
              <button className="btn ghost" onClick={() => act(() => api(`/api/files/${f.id}/undo-checkout`, { method: "POST" }))}>{mine ? "Undo check-out" : "Release check-out"}</button>
            )}
            {can("files.upload") && !locked && !lockedByOther && !mine && <button className="btn" onClick={() => versionInput.current?.click()}>Upload new version</button>}
            {can("files.share") && !f.archivedAt && <button className="btn ghost" onClick={() => setSharing(true)}>Share</button>}
            {can("files.archive") && !locked && !f.archivedAt && <button className="btn ghost" disabled={!master && !!f.checkedOutById} title={!master && f.checkedOutById ? "Check it in first." : undefined} onClick={() => act(() => api(`/api/files/${f.id}/archive`, { method: "POST" }))}>Archive</button>}
            {can("files.archive") && f.archivedAt && <button className="btn" onClick={() => act(() => api(`/api/files/${f.id}/restore`, { method: "POST" }))}>Restore</button>}
            {sharing && <ShareDialog kind="file" targetId={f.id} name={f.name} onClose={() => setSharing(false)} />}
            <input ref={versionInput} type="file" hidden onChange={(e) => { newVersion(e.target.files?.[0]); e.target.value = ""; }} />
          </div>
          {can("files.upload") && !locked && !lockedByOther && <div className="drop-hint no-print">Drop a file on this card to save it as the next version. The name stays {f.name}.</div>}
        </article>

        <aside className="versions">
          <div className="section-label flush">Versions</div>
          <ol>
            {d.versions.map((v) => (
              <li key={v.number} className={v.number === view ? "on" : ""}>
                <button className="v-pick" onClick={() => setShown(v.number)}>
                  <b>v{v.number}</b>{v.number === f.version && <span className="cur">Current</span>}
                  <small>{fmtDate(v.uploadedAt)}{v.uploadedByName && ` · ${v.uploadedByName}`}</small>
                  {v.note && <em>{v.note}</em>}
                </button>
                <a className="v-dl" href={`/api/files/${f.id}/download?v=${v.number}`} title={`Download version ${v.number}`}>↓</a>
              </li>
            ))}
          </ol>
        </aside>
      </div>

      <div className="section-label">Preview {view !== f.version && <span className="kicker">Version {view}</span>}</div>
      <Preview file={f} version={view} />

      {checkin && (
        <div className="modal-back" onClick={() => setCheckin(null)}>
          <form className="modal" onClick={(e) => e.stopPropagation()} onSubmit={(e) => { e.preventDefault(); doCheckin(); }}>
            <h2>Check in {f.name}</h2>
            <p>Attach the edited file to save it as version {f.version + 1}, or check in with no changes.</p>
            <div className="fields">
              <label>Edited file <small>Optional. Its name is ignored; the file keeps its name.</small><input type="file" onChange={(e) => setCheckin({ ...checkin, file: e.target.files?.[0] ?? null })} /></label>
              <label>Note <small>Optional</small><input value={checkin.note} onChange={(e) => setCheckin({ ...checkin, note: e.target.value })} /></label>
            </div>
            <div className="modal-actions">
              <button type="button" className="rb" onClick={() => setCheckin(null)}>Cancel</button>
              <button className="rb primary">{checkin.file ? "Check in new version" : "Check in"}</button>
            </div>
          </form>
        </div>
      )}
      <ChangeHistory type="file" id={id} />
    </section>
  );
}
