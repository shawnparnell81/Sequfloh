import { useEffect, useRef, useState } from "react";
import { Link, useParams } from "react-router-dom";
import { api } from "../../lib/api";

type EditorCfg = { savesInPlace?: boolean; documentServerUrl: string; config: Record<string, unknown> & { document: { title: string } } };
declare global { interface Window { DocsAPI?: { DocEditor: new (id: string, cfg: unknown) => { destroyEditor: () => void } } } }

/** Opens the file in the company's own document server, so Excel and Word keep every formula and layout. */
export function Editor() {
  const { id } = useParams();
  const [error, setError] = useState("");
  const [title, setTitle] = useState("");
  const [inPlace, setInPlace] = useState(false);
  const holder = useRef<{ destroyEditor: () => void } | null>(null);

  useEffect(() => {
    let gone = false;
    api<EditorCfg>(`/api/files/${id}/editor`).then((c) => {
      if (gone) return;
      setTitle(c.config.document.title);
      setInPlace(!!c.savesInPlace);
      const start = () => { if (!gone && window.DocsAPI) holder.current = new window.DocsAPI.DocEditor("torqd-editor", { ...c.config, width: "100%", height: "100%" }); };
      if (window.DocsAPI) return start();
      const s = document.createElement("script");
      s.src = `${c.documentServerUrl}/web-apps/apps/api/documents/api.js`;
      s.onload = start;
      s.onerror = () => setError("The document server didn't answer. Check that it's running.");
      document.body.appendChild(s);
    }).catch((e) => setError(e.message));
    return () => { gone = true; holder.current?.destroyEditor(); };
  }, [id]);

  return (
    <div className="editor-page">
      <div className="editor-bar no-print">
        <Link to={`/files/file/${id}`} className="btn">← Back to file</Link>
        <b>{title}</b>
        <span className="count">{inPlace ? "Changes save to this file. The version doesn't change." : "Changes save to a new version when the editor closes."}</span>
      </div>
      {error ? <section className="content"><div className="error">{error}</div></section> : <div className="editor-host"><div id="torqd-editor" /></div>}
    </div>
  );
}
