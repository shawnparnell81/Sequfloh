import { useCallback, useEffect, useState, type ReactNode } from "react";
import { useNavigate } from "react-router-dom";
import { api, type FileRec, type VersionRec } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import { editable, fmtSize, kindName } from "../../lib/files";
import { PrintButton } from "../../components/RecordBar";
import { Preview } from "../files/Preview";
import { fmtDate } from "../admin/AdminFrame";
import { EngFrame } from "./EngFrame";
import { ViewWord } from "../../components/ViewWord";

type Tab = { file: FileRec | null; path: string | null; versions: VersionRec[] };

export function EngWorkbook({ title, endpoint, top }: { title: string; endpoint: string; top?: ReactNode }) {
  const navigate = useNavigate();
  const { can } = useAuth();
  const [d, setD] = useState<Tab | null>(null);
  const [docServer, setDocServer] = useState<boolean | null>(null);
  const [error, setError] = useState("");
  useEffect(() => { api<Tab>(endpoint).then(setD).catch((e) => setError(e.message)); }, [endpoint]);
  useEffect(() => { api<{ documentServer: { configured: boolean } }>("/api/config").then((c) => setDocServer(c.documentServer.configured)).catch(() => setDocServer(false)); }, []);
  if (!d) return <EngFrame title={title}>{top}{error && <div className="error">{error}</div>}</EngFrame>;
  if (!d.file) return (
    <EngFrame title={title}>
      {top}
      {error && <div className="error">{error}</div>}
      <div className="drop-empty"><b>No file chosen</b><span>An Admin can point this tab at a File Room file in Admin · Document settings.</span></div>
    </EngFrame>
  );
  const f = d.file;
  return (
    <EngFrame title={title} kicker={f.name}>
      {error && <div className="error">{error}</div>}
      {top}
      <div className="file-actions no-print">
        <a className="btn primary" href={`/api/files/${f.id}/download`}>Download</a>
        <ViewWord name={f.name} to={`/files/file/${f.id}/edit?view=1`} />
        {editable(f.extension) && can("files.edit") && (
          <button className="btn dark" disabled={!docServer} onClick={() => navigate(`/files/file/${f.id}/edit`)}
            title={docServer ? undefined : "The document server isn't set up yet. Admin connects it in settings."}>
            Open in editor{docServer === false ? " · not configured" : ""}
          </button>
        )}
        <span className="spacer" /><PrintButton />
      </div>
      <div className="muted small">{kindName(f.extension)} · {fmtSize(f.size)} · v{f.version} · Last saved {fmtDate(f.updatedAt)}{f.updatedByName && ` · ${f.updatedByName}`}</div>
      {d.path && <p className="muted small">From the File Room: {d.path}</p>}
      <p className="muted small no-print">Edit in the document editor to change or add rows. Saving writes back to this same file. The revision is never changed automatically.</p>
      <div className="section-label">Preview</div>
      <Preview file={f} version={f.version} />
    </EngFrame>
  );
}

export function Calibration() { return <EngWorkbook title="Calibration" endpoint="/api/eng/docs/calibration" />; }

type MasterList = {
  folder: { id: string; name: string } | null;
  rootId: string | null;
  path: string | null;
  crumbs: { id: string; name: string }[];
  folders: { id: string; name: string; files: number }[];
  files: { id: string; name: string }[];
};

/** The master document workbook, plus the LST- lists in the quality manual folder, in the same folders as on the X: drive. */
export function MasterDocuments() {
  const [folderId, setFolderId] = useState("");
  const [fileId, setFileId] = useState("");
  const [list, setList] = useState<MasterList | null>(null);
  const [error, setError] = useState("");
  const load = useCallback(() => {
    const q = folderId ? `?folderId=${encodeURIComponent(folderId)}` : "";
    api<MasterList>(`/api/eng/docs/master-lists${q}`).then(setList).catch((e) => setError(e.message));
  }, [folderId]);
  useEffect(() => { load(); }, [load]);
  const endpoint = fileId ? `/api/eng/docs/master-documents?fileId=${encodeURIComponent(fileId)}` : "/api/eng/docs/master-documents";
  const crumbs = (list?.crumbs ?? []).filter((c) => c.id !== list?.rootId);
  const top = list?.folder ? (
    <>
      {error && <div className="error">{error}</div>}
      <nav className="crumbs no-print" aria-label="Master list folder path">
        <button type="button" className={!folderId ? "here" : ""} onClick={() => setFolderId("")}>{list.folder.name}</button>
        {crumbs.map((c) => <span key={c.id}><i>/</i><button type="button" className={c.id === folderId ? "here" : ""} onClick={() => setFolderId(c.id)}>{c.name}</button></span>)}
      </nav>
      {list.folders.length > 0 && (
        <ul className="df-subfolders no-print">
          {list.folders.map((f) => <li key={f.id}><button type="button" onClick={() => setFolderId(f.id)}>📁 {f.name}</button> <span className="muted small">{f.files} list{f.files === 1 ? "" : "s"}</span></li>)}
        </ul>
      )}
      {list.files.length > 0 && (
        <ul className="df-subfolders no-print">
          {list.files.map((f) => <li key={f.id}><button type="button" onClick={() => setFileId(f.id)}>{f.name}</button></li>)}
        </ul>
      )}
      <p className="muted small no-print">Lists (LST-) in this folder. Other files in the same folder stay in Files.</p>
    </>
  ) : error ? <div className="error">{error}</div> : null;
  return <EngWorkbook title="Master Documents" endpoint={endpoint} top={top} />;
}
