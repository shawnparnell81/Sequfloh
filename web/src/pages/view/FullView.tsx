import { useEffect, useRef, useState, type ReactNode } from "react";
import { useNavigate, useParams } from "react-router-dom";
import { api, upload, type AppConfig, type FileRec } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import type { MarkupRec } from "../../lib/eng";
import type { WoDetail } from "../../lib/wo";
import { DrawingViewer } from "../../components/DrawingViewer";
import { Preview } from "../files/Preview";

const ZOOMS = [0.5, 0.75, 1, 1.25, 1.5, 2, 3, 4];

/** The slim bar across the top of a full-screen window: what's open, its tools, and Close. Hidden when printing. */
function TopBar({ kind, title, sub, children }: { kind: string; title: string; sub?: string; children?: ReactNode }) {
  const [fs, setFs] = useState(false);
  useEffect(() => { const on = () => setFs(!!document.fullscreenElement); document.addEventListener("fullscreenchange", on); return () => document.removeEventListener("fullscreenchange", on); }, []);
  useEffect(() => { document.title = `${title} · TORQ'D`; }, [title]);
  return (
    <header className="fv-bar no-print">
      <span className="stamp">T</span>
      <span className="fv-kind">{kind}</span>
      <b className="fv-title">{title}</b>
      {sub && <span className="fv-sub">{sub}</span>}
      <span className="fv-tools">{children}
        <button className="fvb" onClick={() => (fs ? document.exitFullscreen() : document.documentElement.requestFullscreen().catch(() => undefined))}>{fs ? "Exit full screen" : "Full screen"}</button>
        <button className="fvb close" onClick={() => window.close()}>Close window</button>
      </span>
    </header>
  );
}

function useWo(id: string | undefined) {
  const [w, setW] = useState<WoDetail | null>(null);
  const [error, setError] = useState("");
  useEffect(() => { api<WoDetail>(`/api/wo/${id}`).then(setW).catch((e) => setError(e.message)); }, [id]);
  return { w, error };
}

function Zoom({ zoom, setZoom }: { zoom: number; setZoom: (z: number) => void }) {
  const i = ZOOMS.indexOf(zoom);
  return (
    <span className="fv-zoom">
      <button className="fvb" disabled={i <= 0} onClick={() => setZoom(ZOOMS[i - 1])} aria-label="Zoom out">−</button>
      <b className="mono">{Math.round(zoom * 100)}%</b>
      <button className="fvb" disabled={i >= ZOOMS.length - 1} onClick={() => setZoom(ZOOMS[i + 1])} aria-label="Zoom in">+</button>
      <button className="fvb" onClick={() => setZoom(1)}>Fit width</button>
    </span>
  );
}

/** A work order's drawing, the revision captured on the order, filling the whole window. Zoom, print, download. */
export function FullDrawing() {
  const { id } = useParams();
  const { w, error } = useWo(id);
  const [zoom, setZoom] = useState(1);
  const [marks, setMarks] = useState<MarkupRec[]>([]);
  const [showMarks, setShowMarks] = useState(true);
  useEffect(() => { api<MarkupRec[]>(`/api/wo/${id}/drawing/markups`).then(setMarks).catch(() => undefined); }, [id]);
  if (error) return <div className="fv"><TopBar kind="Drawing" title="Couldn't open" /><div className="fv-msg error">{error}</div></div>;
  if (!w) return <div className="fv"><div className="fv-msg">Opening drawing…</div></div>;
  if (!w.drawing?.revisionId) return <div className="fv"><TopBar kind="Drawing" title={w.number} /><div className="fv-msg">No drawing file on this order.</div></div>;
  const name = w.drawing.fileName ?? "";
  const kind = /\.pdf$/i.test(name) ? "pdf" : /\.(png|jpe?g|gif|webp)$/i.test(name) ? "image" : "none";
  return (
    <div className="fv">
      <TopBar kind="Drawing" title={`${w.drawing.number} · Rev ${w.drawing.revision}`} sub={`${w.number} · ${name}`}>
        {kind !== "none" && <Zoom zoom={zoom} setZoom={setZoom} />}
        {marks.length > 0 && <button className={`fvb${showMarks ? " on" : ""}`} onClick={() => setShowMarks(!showMarks)}>Markups {showMarks ? "on" : "off"}</button>}
        <button className="fvb" onClick={() => window.print()}>Print</button>
        <a className="fvb" href={`/api/wo/${id}/drawing/file?download=true`}>Download</a>
      </TopBar>
      <main className="fv-scroll">
        <div className="fv-paper">
          <DrawingViewer src={`/api/wo/${id}/drawing/file`} kind={kind} marks={showMarks ? marks : []} tool="none" onAdd={() => undefined} onSelect={() => undefined} selectedId={null} zoom={zoom} />
        </div>
      </main>
    </div>
  );
}

/** The work instruction attached to a repair order, full window. */
export function FullWi() {
  const { id } = useParams();
  const { w, error } = useWo(id);
  const [zoom, setZoom] = useState(1);
  if (error) return <div className="fv"><TopBar kind="Work instruction" title="Couldn't open" /><div className="fv-msg error">{error}</div></div>;
  if (!w) return <div className="fv"><div className="fv-msg">Opening…</div></div>;
  const wi = w.workInstruction;
  if (!wi) return <div className="fv"><TopBar kind="Work instruction" title={w.number} /><div className="fv-msg">No work instruction on this order.</div></div>;
  const name = wi.fileName ?? "";
  const pdf = /\.pdf$/i.test(name);
  return (
    <div className="fv">
      <TopBar kind="Work instruction" title={`${wi.number} · Rev ${wi.revision}`} sub={`${w.number} · ${wi.title}`}>
        {pdf && <Zoom zoom={zoom} setZoom={setZoom} />}
        <button className="fvb" onClick={() => window.print()}>Print</button>
        <a className="fvb" href={`/api/wo/${id}/wi/file?download=true`}>Download</a>
      </TopBar>
      <main className="fv-scroll">
        <div className={pdf ? "fv-paper" : "fv-doc"}>
          {pdf ? <DrawingViewer src={`/api/wo/${id}/wi/file`} kind="pdf" marks={[]} tool="none" onAdd={() => undefined} onSelect={() => undefined} selectedId={null} zoom={zoom} />
            : <Preview file={{ id: wi.id, name, extension: name.split(".").pop() ?? "" }} version={1} previewUrl={`/api/wo/${id}/wi/preview`} inlineUrl={`/api/wo/${id}/wi/file`} />}
        </div>
      </main>
    </div>
  );
}

/** Opening the validation form: makes this order's copy of the blank (once), then shows that copy. The blank is never touched. */
export function FullFormStart() {
  const { id } = useParams();
  const navigate = useNavigate();
  const { can } = useAuth();
  const [error, setError] = useState("");
  const started = useRef(false);
  useEffect(() => {
    if (started.current) return; started.current = true;
    (async () => {
      try {
        const w = await api<WoDetail>(`/api/wo/${id}`);
        if (w.filledForm) return navigate(`/view/wo-file/${w.filledForm.id}`, { replace: true });
        if (!w.validationForm) throw new Error("No validation form is linked to this order.");
        if (!can("wo.work")) throw new Error("Nobody has started this form yet, and you don't have permission to start it.");
        const r = await api<{ fileId: string }>(`/api/wo/${id}/validation/fill`, { method: "POST" });
        navigate(`/view/wo-file/${r.fileId}`, { replace: true });
      } catch (e) { setError((e as Error).message); }
    })();
  }, [id, navigate, can]);
  return <div className="fv"><TopBar kind="Validation form" title={error ? "Couldn't open" : "Opening…"} />{error ? <div className="fv-msg error">{error}</div> : <div className="fv-msg">Making this order's copy of the form…</div>}</div>;
}

type EditorCfg = { documentServerUrl: string; config: Record<string, unknown> };
type WoFileInfo = { file: FileRec; workOrder: { id: string; number: string; status: string }; copiedFromFileId: string | null };
const EDITABLE = ["xlsx", "xlsm", "xls", "ods", "csv", "docx", "docm", "doc", "odt", "rtf", "txt", "pptx", "pdf"];

/**
 * A file on a work order, full window. With the document server set up, Excel and Word open in its full desktop layout,
 * ribbon across the top, and saves go back to this order as new versions. Until then it shows the full-screen preview.
 */
export function FullWoFile() {
  const { fid } = useParams();
  const { can } = useAuth();
  const [info, setInfo] = useState<WoFileInfo | null>(null);
  const [cfg, setCfg] = useState<AppConfig | null>(null);
  const [error, setError] = useState("");
  const [note, setNote] = useState("");
  const load = () => api<WoFileInfo>(`/api/wo-files/${fid}`).then(setInfo).catch((e) => setError(e.message));
  useEffect(() => { load(); api<AppConfig>("/api/config").then(setCfg).catch(() => setCfg(null)); }, [fid]); // eslint-disable-line react-hooks/exhaustive-deps

  if (error) return <div className="fv"><TopBar kind="Form" title="Couldn't open" /><div className="fv-msg error">{error}</div></div>;
  if (!info || !cfg) return <div className="fv"><div className="fv-msg">Opening…</div></div>;
  const f = info.file;
  const open = ["New", "In work", "On hold"].includes(info.workOrder.status);
  const kind = info.copiedFromFileId ? "Validation form" : "Order file";
  if (cfg.documentServer.configured && EDITABLE.includes(f.extension.toLowerCase()))
    return <div className="fv editor-mode"><TopBar kind={kind} title={f.name} sub={`${info.workOrder.number} · saves back to this order`} /><OfficeEditor fileId={f.id} /></div>;

  const replace = async (file: File) => {
    try {
      const fd = new FormData(); fd.append("file", file);
      await upload(`/api/wo-files/${f.id}/version`, fd);
      setNote(`Saved as version ${f.version + 1} on ${info.workOrder.number}.`); setError(""); await load();
    } catch (e) { setNote((e as Error).message); }
  };
  return (
    <div className="fv">
      <TopBar kind={kind} title={f.name} sub={`${info.workOrder.number} · version ${f.version}${f.updatedByName ? ` · ${f.updatedByName}` : ""}`}>
        <button className="fvb" onClick={() => window.print()}>Print</button>
        <a className="fvb" href={`/api/wo-files/${f.id}/content`}>Download</a>
        {can("wo.work") && open && <label className="fvb hot">Upload filled copy<input type="file" hidden accept={`.${f.extension}`} onChange={(e) => e.target.files?.[0] && replace(e.target.files[0])} /></label>}
      </TopBar>
      <div className="fv-strip no-print">
        <b>Preview.</b> In-app editing with the full Excel and Word toolbar turns on once the document server is set up. Until then: Download, fill it in Excel or Word, then Upload filled copy — it saves back to {info.workOrder.number} under the same name. {info.copiedFromFileId && "The blank form is never changed."}
        {note && <span className="fv-note">{note}</span>}
      </div>
      <main className="fv-scroll">
        <div className="fv-doc wide">
          <Preview key={f.version} file={f} version={f.version} previewUrl={`/api/wo-files/${f.id}/preview?v=${f.version}`} inlineUrl={`/api/wo-files/${f.id}/content?inline=true&v=${f.version}`} />
        </div>
      </main>
    </div>
  );
}

declare global { interface Window { DocsAPI?: { DocEditor: new (id: string, cfg: unknown) => { destroyEditor: () => void } } } }

function OfficeEditor({ fileId }: { fileId: string }) {
  const [error, setError] = useState("");
  const holder = useRef<{ destroyEditor: () => void } | null>(null);
  useEffect(() => {
    let gone = false;
    api<EditorCfg>(`/api/files/${fileId}/editor`).then((c) => {
      if (gone) return;
      const start = () => { if (!gone && window.DocsAPI) holder.current = new window.DocsAPI.DocEditor("torqd-full-editor", c.config); };
      if (window.DocsAPI) return start();
      const s = document.createElement("script");
      s.src = `${c.documentServerUrl}/web-apps/apps/api/documents/api.js`;
      s.onload = start;
      s.onerror = () => setError("The document server didn't answer. Check that it's running.");
      document.body.appendChild(s);
    }).catch((e) => setError(e.message));
    return () => { gone = true; holder.current?.destroyEditor(); };
  }, [fileId]);
  return error ? <div className="fv-msg error">{error}</div> : <div className="fv-editor"><div id="torqd-full-editor" /></div>;
}
