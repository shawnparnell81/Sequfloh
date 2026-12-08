import { useEffect, useRef, useState } from "react";
import { Link, useParams, useSearchParams } from "react-router-dom";
import { api } from "../../lib/api";

type EditorCfg = { savesInPlace?: boolean; documentServerUrl: string; config: Record<string, unknown> & { document: { title: string }; editorConfig?: { mode?: string } } };
declare global { interface Window { DocsAPI?: { DocEditor: new (id: string, cfg: unknown) => { destroyEditor: () => void } } } }

/** Opens a document in ONLYOFFICE. viewOnly has no save, so the file is not changed. */
export function OfficePane({ configUrl, backTo, viewOnly }: { configUrl: string; backTo: string; viewOnly: boolean }) {
  const [error, setError] = useState("");
  const [title, setTitle] = useState("");
  const [inPlace, setInPlace] = useState(false);
  const holder = useRef<{ destroyEditor: () => void } | null>(null);

  useEffect(() => {
    let gone = false;
    api<EditorCfg>(configUrl).then((c) => {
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
  }, [configUrl]);

  const note = viewOnly ? "View only. This doesn't change the file." : inPlace ? "Changes save to this file. The version doesn't change." : "Changes save to a new version when the editor closes.";
  return (
    <div className="editor-page">
      <div className="editor-bar no-print">
        <Link to={backTo} className="btn">← Back</Link>
        <b>{title}</b>
        <span className="count">{note}</span>
      </div>
      {error ? <section className="content"><div className="error">{error}</div></section> : <div className="editor-host"><div id="torqd-editor" /></div>}
    </div>
  );
}

/** Opens the file in the company's own document server, so Excel and Word keep every formula and layout. */
export function Editor() {
  const { id } = useParams();
  const [params] = useSearchParams();
  const viewOnly = params.get("view") === "1";
  return <OfficePane configUrl={`/api/files/${id}/editor${viewOnly ? "?view=1" : ""}`} backTo={`/files/file/${id}`} viewOnly={viewOnly} />;
}

export function WiView() {
  const { id } = useParams();
  return <OfficePane configUrl={`/api/eng/wi/${id}/editor`} backTo={`/engineering/wi/${id}`} viewOnly />;
}

export function WiRevisionView() {
  const { rid } = useParams();
  return <OfficePane configUrl={`/api/eng/wi/revisions/${rid}/editor`} backTo="/engineering/wi" viewOnly />;
}

export function DrawingRevisionView() {
  const { rid } = useParams();
  return <OfficePane configUrl={`/api/eng/drawings/revisions/${rid}/editor`} backTo="/engineering/drawings" viewOnly />;
}
