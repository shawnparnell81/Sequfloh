import { useEffect, useState } from "react";
import { useNavigate } from "react-router-dom";
import { api, type FileRec, type VersionRec } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import { editable, fmtSize, kindName } from "../../lib/files";
import { PrintButton } from "../../components/RecordBar";
import { Preview } from "../files/Preview";
import { fmtDate } from "../admin/AdminFrame";
import { EngFrame } from "./EngFrame";

type Tab = { file: FileRec | null; path: string | null; versions: VersionRec[] };

export function EngWorkbook({ title, endpoint }: { title: string; endpoint: string }) {
  const navigate = useNavigate();
  const { can } = useAuth();
  const [d, setD] = useState<Tab | null>(null);
  const [docServer, setDocServer] = useState<boolean | null>(null);
  const [error, setError] = useState("");
  useEffect(() => { api<Tab>(endpoint).then(setD).catch((e) => setError(e.message)); }, [endpoint]);
  useEffect(() => { api<{ documentServer: { configured: boolean } }>("/api/config").then((c) => setDocServer(c.documentServer.configured)).catch(() => setDocServer(false)); }, []);
  if (!d) return <EngFrame title={title}>{error && <div className="error">{error}</div>}</EngFrame>;
  if (!d.file) return (
    <EngFrame title={title}>
      {error && <div className="error">{error}</div>}
      <div className="drop-empty"><b>No file chosen</b><span>An Admin can point this tab at a File Room file in Admin · Document settings.</span></div>
    </EngFrame>
  );
  const f = d.file;
  return (
    <EngFrame title={title} kicker={f.name}>
      {error && <div className="error">{error}</div>}
      <div className="file-actions no-print">
        <a className="btn primary" href={`/api/files/${f.id}/download`}>Download</a>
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
export function MasterDocuments() { return <EngWorkbook title="Master Documents" endpoint="/api/eng/docs/master-documents" />; }
