import { useCallback, useEffect, useState } from "react";
import { Link, useNavigate, useParams } from "react-router-dom";
import { api, type FileRec, type VersionRec } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import { ATTACHMENT_TYPES, ImportButtons, MB, sendFile } from "../../lib/imports";
import { editable, fmtSize, kindName, typeBadge } from "../../lib/files";
import { PrintButton } from "../../components/RecordBar";
import { EditApproval } from "../../components/EditApproval";
import { Preview } from "../files/Preview";
import { fmtDate } from "../admin/AdminFrame";
import { EngFrame } from "./EngFrame";
import { ViewWord } from "../../components/ViewWord";

type List = {
  folder: { id: string; name: string } | null; path: string | null; rootId?: string | null;
  crumbs?: { id: string; name: string }[];
  folders?: { id: string; name: string; files: number }[];
  files: { file: FileRec; approval?: { required: boolean; status?: string } }[];
};
type Detail = { file: FileRec; versions: VersionRec[] };

export function Procedures() {
  const navigate = useNavigate();
  const { can } = useAuth();
  const [folderId, setFolderId] = useState("");
  const [data, setData] = useState<List | null>(null);
  const [error, setError] = useState("");
  const load = useCallback(() => api<List>(`/api/eng/docs/procedures${folderId ? `?folderId=${encodeURIComponent(folderId)}` : ""}`).then(setData).catch((e) => setError(e.message)), [folderId]);
  useEffect(() => { load(); }, [load]);
  const crumbs = (data?.crumbs ?? []).filter((c) => c.id !== data?.rootId);
  return (
    <EngFrame title="Procedures" kicker={data?.files ? `${data.files.length} file${data.files.length === 1 ? "" : "s"}` : undefined}>
      {error && <div className="error">{error}</div>}
      <div className="pm-tools no-print"><span className="spacer" />{data?.folder && can("files.upload") && <ImportButtons accept={ATTACHMENT_TYPES} maxBytes={10 * MB} send={sendFile("/api/eng/docs/procedures/import")} onDone={load} what="file" note={`Files go straight into the Procedures folder (${data.path ?? data.folder.name}) under their own names. A whole folder is imported file by file into that same folder; a file with a name already there is skipped.`} />}<PrintButton /></div>
      {data?.folder && (
        <nav className="crumbs no-print" aria-label="Procedures folder path">
          <button type="button" className={!folderId ? "here" : ""} onClick={() => setFolderId("")}>Procedures</button>
          {crumbs.map((c) => <span key={c.id}><i>/</i><button type="button" className={c.id === folderId ? "here" : ""} onClick={() => setFolderId(c.id)}>{c.name}</button></span>)}
        </nav>
      )}
      {!!data?.folders?.length && (
        <ul className="df-subfolders no-print">
          {data.folders.map((f) => <li key={f.id}><button type="button" onClick={() => setFolderId(f.id)}>📁 {f.name}</button> <span className="muted small">{f.files} file{f.files === 1 ? "" : "s"}</span></li>)}
        </ul>
      )}
      {data && !data.folder && <div className="drop-empty"><b>No Procedures folder chosen</b><span>An Admin can point this tab at a File Room folder in Admin · Document settings.</span></div>}
      {data?.folder && data.files.length === 0 && <div className="drop-empty"><b>No files in {data.folder.name}</b></div>}
      {data && data.files.length > 0 && (
        <table className="grid-table">
          <thead><tr><th>File</th><th>Type</th><th>Last saved</th></tr></thead>
          <tbody>{data.files.map(({ file: f }) => {
            const b = typeBadge(f.extension);
            return (
              <tr key={f.id} onClick={() => navigate(`/engineering/procedures/${f.id}`)}>
                <td className="strong"><span className="fname"><span className={`ftype ${b.tone}`}>{b.label}</span><Link to={`/engineering/procedures/${f.id}`}>{f.name}</Link></span></td>
                <td>{kindName(f.extension)}</td>
                <td>{fmtDate(f.updatedAt)}{f.updatedByName && ` · ${f.updatedByName}`}</td>
              </tr>
            );
          })}</tbody>
        </table>
      )}
      {data?.path && <p className="muted small no-print">From the File Room: {data.path}</p>}
    </EngFrame>
  );
}

export function ProcedureFile() {
  const { id } = useParams();
  const navigate = useNavigate();
  const { can } = useAuth();
  const [d, setD] = useState<Detail | null>(null);
  const [docServer, setDocServer] = useState<boolean | null>(null);
  const [error, setError] = useState("");
  useEffect(() => { api<Detail>(`/api/files/${id}`).then(setD).catch((e) => setError(e.message)); }, [id]);
  useEffect(() => { api<{ documentServer: { configured: boolean } }>("/api/config").then((c) => setDocServer(c.documentServer.configured)).catch(() => setDocServer(false)); }, []);
  if (!d) return <EngFrame title="Procedures">{error && <div className="error">{error}</div>}</EngFrame>;
  const f = d.file;
  return (
    <EngFrame title={f.name} kicker="Procedures">
      {error && <div className="error">{error}</div>}
      <div className="file-actions no-print">
        <a className="btn primary" href={`/api/files/${f.id}/download`}>Download</a>
        <ViewWord name={f.name} to={`/files/file/${f.id}/edit?view=1`} />
        {editable(f.extension) && can("files.edit") && (
          <button className="btn dark" disabled={!docServer} onClick={() => navigate(`/files/file/${f.id}/edit`)}
            title={docServer ? undefined : "The document server isn't set up yet. Admin connects it in settings."}>
            Open in editor{docServer === false ? " · not configured" : ""}
          </button>
        )}
        <EditApproval area="policies-procedures" fileId={f.id} name={f.name} />
        <span className="spacer" /><PrintButton />
        {can("files.delete") && <button className="btn ghost danger-text" onClick={async () => { if (!confirm(`Delete ${f.name}? It is removed from the File Room too.`)) return; try { await api(`/api/files/${f.id}`, { method: "DELETE" }); navigate("/engineering/procedures"); } catch (e) { setError((e as Error).message); } }}>Delete</button>}
      </div>
      <div className="muted small">{kindName(f.extension)} · {fmtSize(f.size)} · v{f.version} · Last saved {fmtDate(f.updatedAt)}{f.updatedByName && ` · ${f.updatedByName}`}</div>
      <div className="section-label">Preview</div>
      <Preview file={f} version={f.version} />
    </EngFrame>
  );
}
