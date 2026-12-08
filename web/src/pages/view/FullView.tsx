import { useEffect, useRef, useState, type ReactNode } from "react";
import { useNavigate, useParams, useSearchParams } from "react-router-dom";
import { api, upload, type AppConfig, type FileRec } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import { fileStem, withTypedName } from "../../lib/forms";
import type { MarkupRec } from "../../lib/eng";
import type { WoDetail } from "../../lib/wo";
import { DrawingViewer } from "../../components/DrawingViewer";
import { Preview } from "../files/Preview";
import { SaveCompleted } from "../forms/SaveCompleted";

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
  const [params] = useSearchParams();
  const drawingId = params.get("drawingId");
  const { w, error } = useWo(id);
  const [zoom, setZoom] = useState(1);
  const [marks, setMarks] = useState<MarkupRec[]>([]);
  const [showMarks, setShowMarks] = useState(true);
  const list = w?.drawings?.length ? w.drawings : w?.drawing ? [w.drawing] : [];
  const d = (drawingId ? list.find((x) => x.id === drawingId) : null) ?? list[0] ?? w?.drawing ?? null;
  const qs = d?.id ? `?drawingId=${d.id}` : "";
  useEffect(() => { api<MarkupRec[]>(`/api/wo/${id}/drawing/markups${qs}`).then(setMarks).catch(() => undefined); }, [id, qs]);
  if (error) return <div className="fv"><TopBar kind="Drawing" title="Couldn't open" /><div className="fv-msg error">{error}</div></div>;
  if (!w) return <div className="fv"><div className="fv-msg">Opening drawing…</div></div>;
  if (!d?.revisionId) return <div className="fv"><TopBar kind="Drawing" title={w.number} /><div className="fv-msg">No drawing file on this order.</div></div>;
  const name = d.fileName ?? "";
  const kind = /\.pdf$/i.test(name) ? "pdf" : /\.(png|jpe?g|gif|webp)$/i.test(name) ? "image" : "none";
  return (
    <div className="fv">
      <TopBar kind="Drawing" title={`${d.number} · Rev ${d.revision}`} sub={`${w.number} · ${name}`}>
        {kind !== "none" && <Zoom zoom={zoom} setZoom={setZoom} />}
        {marks.length > 0 && <button className={`fvb${showMarks ? " on" : ""}`} onClick={() => setShowMarks(!showMarks)}>Markups {showMarks ? "on" : "off"}</button>}
        <button className="fvb" onClick={() => window.print()}>Print</button>
        <a className="fvb" href={`/api/wo/${id}/drawing/file${qs}${qs ? "&" : "?"}download=true`}>Download</a>
      </TopBar>
      <main className="fv-scroll">
        <div className="fv-paper">
          <DrawingViewer src={`/api/wo/${id}/drawing/file${qs}`} kind={kind} marks={showMarks ? marks : []} tool="none" onAdd={() => undefined} onSelect={() => undefined} selectedId={null} zoom={zoom} />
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
  const [cfg, setCfg] = useState<AppConfig | null>(null);
  useEffect(() => { api<AppConfig>("/api/config").then(setCfg).catch(() => setCfg({ documentServer: { configured: false } } as AppConfig)); }, []);
  if (error) return <div className="fv"><TopBar kind="Work instruction" title="Couldn't open" /><div className="fv-msg error">{error}</div></div>;
  if (!w) return <div className="fv"><div className="fv-msg">Opening…</div></div>;
  const wi = w.workInstruction;
  if (!wi) return <div className="fv"><TopBar kind="Work instruction" title={w.number} /><div className="fv-msg">No work instruction on this order.</div></div>;
  const name = wi.fileName ?? "";
  const pdf = /\.pdf$/i.test(name);
  const word = /\.(doc|docx)$/i.test(name);
  if (word && cfg?.documentServer.configured) {
    return (
      <div className="fv editor-mode">
        <TopBar kind="Work instruction" title={`${wi.number} · Rev ${wi.revision}`} sub={`${w.number} · view only. This doesn't change the file.`}>
          <a className="fvb" href={`/api/wo/${id}/wi/file?download=true`}>Download</a>
        </TopBar>
        <OfficeEditor editorUrl={`/api/wo/${id}/wi/editor`} />
      </div>
    );
  }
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

/** Opening the validation form: ask for a file name the first time, make this order's copy of the blank, then show that copy. The blank is never touched. */
export function FullFormStart() {
  const { id } = useParams();
  const navigate = useNavigate();
  const { can } = useAuth();
  const [error, setError] = useState("");
  const [order, setOrder] = useState<WoDetail | null>(null);
  const [name, setName] = useState("");
  const [busy, setBusy] = useState(false);
  const started = useRef(false);
  useEffect(() => {
    if (started.current) return; started.current = true;
    (async () => {
      try {
        const w = await api<WoDetail>(`/api/wo/${id}`);
        if (w.filledForm) return navigate(`/view/wo-file/${w.filledForm.id}`, { replace: true });
        if (!w.validationForm) throw new Error("No validation form is linked to this order.");
        if (!can("wo.work")) throw new Error("Nobody has started this form yet, and you don't have permission to start it.");
        setOrder(w);
        setName(fileStem(w.validationForm.name));
      } catch (e) { setError((e as Error).message); }
    })();
  }, [id, navigate, can]);
  const start = async () => {
    if (!order?.validationForm) return;
    const check = withTypedName(order.validationForm.name, name);
    if (check.error) { setError(check.error); return; }
    setBusy(true); setError("");
    try {
      const r = await api<{ fileId: string }>(`/api/wo/${id}/validation/fill`, { method: "POST", body: { fileName: name.trim() || null } });
      navigate(`/view/wo-file/${r.fileId}`, { replace: true });
    } catch (e) { setError((e as Error).message); setBusy(false); }
  };
  const blank = order?.validationForm;
  const ext = blank?.name.includes(".") ? "." + blank.name.split(".").pop() : "";
  return (
    <div className="fv">
      <TopBar kind="Validation form" title={error && !blank ? "Couldn't open" : (blank?.title ?? "Opening…")} sub={order?.number} />
      {error && !blank ? <div className="fv-msg error">{error}</div>
        : !blank ? <div className="fv-msg">Opening…</div>
        : <div className="fv-msg">
            <p>This starts this order's copy of the blank. The blank isn't touched. Type any file name, for example WO-VAL-2026-001 or TRP-2026-001. The {ext || "original"} extension is kept.</p>
            {error && <div className="error">{error}</div>}
            <label>File name <input className="mono" value={name} onChange={(e) => setName(e.target.value)} autoFocus /></label>
            <p><button className="btn primary" disabled={busy} onClick={start}>{busy ? "Starting…" : "Start and open"}</button></p>
          </div>}
    </div>
  );
}

type EditorCfg = { documentServerUrl: string; config: Record<string, unknown> };
type WoFileInfo = { file: FileRec; workOrder: { id: string; number: string; status: string }; filled: { id: string; status: string; lockedAt: string | null; templateTitle: string | null } | null };
const EDITABLE = ["xlsx", "xlsm", "xls", "ods", "csv", "docx", "docm", "doc", "odt", "rtf", "txt", "pptx", "pdf"];

type FullSpec = {
  kind: string; title: string; sub: string; editorSub: string;
  file: { id: string; name: string; extension: string; version: number };
  previewUrl: string; inlineUrl: string; downloadUrl: string;
  uploadUrl: string | null; uploadTo: string; strip: ReactNode; onSaved: () => Promise<unknown>;
  /** A filled form: offer Save to Files and Save to my computer. */
  filled?: { id: string; workOrderNumber: string | null } | null;
  /** Extra query for the editor (edit=blank to edit a blank itself) and buttons shown above it. */
  editorQuery?: string;
  editorBar?: ReactNode;
};

/**
 * A document full window. With the document server set up, Excel and Word open in its full desktop layout, ribbon across the top,
 * and saves go back where the file belongs as new versions. Until then it shows the full-screen preview with Download and Upload.
 */
function FullFile({ spec }: { spec: FullSpec }) {
  const [cfg, setCfg] = useState<AppConfig | null>(null);
  const [note, setNote] = useState("");
  useEffect(() => { api<AppConfig>("/api/config").then(setCfg).catch(() => setCfg({ documentServer: { configured: false } } as AppConfig)); }, []);
  if (!cfg) return <div className="fv"><div className="fv-msg">Opening…</div></div>;
  const f = spec.file;
  if (cfg.documentServer.configured && EDITABLE.includes(f.extension.toLowerCase()))
    return <div className="fv editor-mode"><TopBar kind={spec.kind} title={spec.title} sub={spec.editorSub}>
      {spec.filled && <SaveCompleted filledId={spec.filled.id} fileName={f.name} workOrderNumber={spec.filled.workOrderNumber} className="fvb" />}
      {spec.editorBar}
    </TopBar><OfficeEditor key={spec.editorQuery ?? ""} fileId={f.id} query={spec.editorQuery} /></div>;
  const replace = async (file: File) => {
    try {
      const fd = new FormData(); fd.append("file", file);
      await upload(spec.uploadUrl!, fd);
      setNote(`Saved as version ${f.version + 1} ${spec.uploadTo}.`); await spec.onSaved();
    } catch (e) { setNote((e as Error).message); }
  };
  return (
    <div className="fv">
      <TopBar kind={spec.kind} title={spec.title} sub={spec.sub}>
        <button className="fvb" onClick={() => window.print()}>Print</button>
        {spec.filled ? <SaveCompleted filledId={spec.filled.id} fileName={f.name} workOrderNumber={spec.filled.workOrderNumber} className="fvb" />
          : <a className="fvb" href={spec.downloadUrl}>Download</a>}
        {spec.uploadUrl && <label className="fvb hot">Upload filled copy<input type="file" hidden accept={`.${f.extension}`} onChange={(e) => e.target.files?.[0] && replace(e.target.files[0])} /></label>}
      </TopBar>
      <div className="fv-strip no-print">{spec.strip}{note && <span className="fv-note">{note}</span>}</div>
      <main className="fv-scroll">
        <div className="fv-doc wide">
          <Preview key={f.version} file={f} version={f.version} previewUrl={spec.previewUrl} inlineUrl={spec.inlineUrl} />
        </div>
      </main>
    </div>
  );
}

const PREVIEW_NOTE = "In-app editing with the full Excel and Word toolbar turns on once the document server is set up. Until then: Download, fill it in Excel or Word, then Upload filled copy";

/** A file on a work order (the order's filled validation form or an attachment), full window. */
export function FullWoFile() {
  const { fid } = useParams();
  const { can } = useAuth();
  const [info, setInfo] = useState<WoFileInfo | null>(null);
  const [error, setError] = useState("");
  const load = () => api<WoFileInfo>(`/api/wo-files/${fid}`).then(setInfo).catch((e) => setError(e.message));
  useEffect(() => { load(); }, [fid]); // eslint-disable-line react-hooks/exhaustive-deps
  if (error) return <div className="fv"><TopBar kind="Form" title="Couldn't open" /><div className="fv-msg error">{error}</div></div>;
  if (!info) return <div className="fv"><div className="fv-msg">Opening…</div></div>;
  const f = info.file;
  const open = ["New", "In work", "On hold"].includes(info.workOrder.status);
  const locked = info.filled && (info.filled.status !== "Draft" || !!info.filled.lockedAt);
  const kind = info.filled ? "Validation form" : "Order file";
  return <FullFile spec={{
    kind, title: info.filled?.templateTitle ?? f.name, file: f,
    sub: `${info.workOrder.number} · ${f.name} · version ${f.version}${info.filled ? ` · ${info.filled.status}` : ""}`,
    editorSub: `${info.workOrder.number} · ${locked ? `${info.filled!.status.toLowerCase()}, view only` : "saves back to this order"}`,
    previewUrl: `/api/wo-files/${f.id}/preview?v=${f.version}`, inlineUrl: `/api/wo-files/${f.id}/content?inline=true&v=${f.version}`, downloadUrl: `/api/wo-files/${f.id}/content`,
    uploadUrl: can("wo.work") && open && !locked ? `/api/wo-files/${f.id}/version` : null, uploadTo: `on ${info.workOrder.number}`,
    strip: locked ? <><b>Locked, completed record.</b> It can be viewed, printed and downloaded. Nobody can change it.</>
      : <><b>Preview.</b> {PREVIEW_NOTE} — it saves back to {info.workOrder.number} under the same name. {info.filled && "The blank form is never changed."}</>,
    onSaved: load, filled: info.filled ? { id: info.filled.id, workOrderNumber: info.workOrder.number } : null,
  }} />;
}

type BlankInfo = { template: { id: string; title: string; fileId: string; fileName: string; extension: string; version: number } };
/** A blank form from the library, full window. Editing it (with permission) saves a new version of the blank. */
export function FullBlank() {
  const { id } = useParams();
  const { can } = useAuth();
  const navigate = useNavigate();
  // the blank opens read-only; editing the blank itself is a separate, deliberate step
  const [editBlank, setEditBlank] = useState(false);
  const [busy, setBusy] = useState(false);
  const [d, setD] = useState<BlankInfo | null>(null);
  const [error, setError] = useState("");
  const load = () => api<BlankInfo>(`/api/forms/${id}`).then(setD).catch((e) => setError(e.message));
  useEffect(() => { load(); }, [id]); // eslint-disable-line react-hooks/exhaustive-deps
  if (error) return <div className="fv"><TopBar kind="Blank form" title="Couldn't open" /><div className="fv-msg error">{error}</div></div>;
  if (!d) return <div className="fv"><div className="fv-msg">Opening…</div></div>;
  const t = d.template;
  return <FullFile spec={{
    kind: "Blank form", title: t.title, file: { id: t.fileId, name: t.fileName, extension: t.extension, version: t.version },
    sub: `${t.fileName} · version ${t.version}`,
    editorSub: editBlank ? "editing the blank itself: saves a new version of the blank" : "the blank, view only. Fill a new copy to fill it in; the blank stays as it is",
    editorQuery: editBlank ? "edit=blank" : undefined,
    editorBar: <>
      {can("forms.fill") && !editBlank && <button className="fvb hot" disabled={busy} onClick={async () => {
        setBusy(true);
        try { const r = await api<{ id: string }>(`/api/forms/${t.id}/fill`, { method: "POST", body: {} }); navigate(`/view/filled/${r.id}`, { replace: true }); }
        catch (e) { setError((e as Error).message); setBusy(false); }
      }}>Fill a new copy</button>}
      {can("forms.manage") && (editBlank
        ? <button className="fvb" onClick={() => setEditBlank(false)}>Done editing the blank</button>
        : <button className="fvb" onClick={() => { if (window.confirm(`Edit the blank ${t.title} itself? Changes save as a new version of the blank, and new copies start from it. To fill in a form, use Fill a new copy instead.`)) setEditBlank(true); }}>Edit the blank</button>)}
    </>,
    previewUrl: `/api/forms/${t.id}/preview?v=${t.version}`, inlineUrl: `/api/forms/${t.id}/content?inline=true&v=${t.version}`, downloadUrl: `/api/forms/${t.id}/content`,
    uploadUrl: null, uploadTo: "",
    strip: <><b>Blank form.</b> To fill it, use Fill a new copy on the form's page — that makes a copy and leaves this blank alone.</>,
    onSaved: load,
  }} />;
}

type FilledInfo = { filled: { id: string; templateTitle: string; fileId: string; fileName: string; version: number; status: string; lockedAt: string | null; reference: string | null; workOrderNumber: string | null } };
/** A filled form, full window. Saves go to this filled copy as new versions while it's a Draft. */
export function FullFilled() {
  const { id } = useParams();
  const { can } = useAuth();
  const [d, setD] = useState<FilledInfo | null>(null);
  const [error, setError] = useState("");
  const load = () => api<FilledInfo>(`/api/forms/filled/${id}`).then(setD).catch((e) => setError(e.message));
  useEffect(() => { load(); }, [id]); // eslint-disable-line react-hooks/exhaustive-deps
  if (error) return <div className="fv"><TopBar kind="Filled form" title="Couldn't open" /><div className="fv-msg error">{error}</div></div>;
  if (!d) return <div className="fv"><div className="fv-msg">Opening…</div></div>;
  const f = d.filled;
  const draft = f.status === "Draft" && !f.lockedAt;
  const where = [f.reference, f.workOrderNumber].filter(Boolean).join(" · ");
  return <FullFile spec={{
    kind: "Filled form", title: f.templateTitle, file: { id: f.fileId, name: f.fileName, extension: f.fileName.split(".").pop() ?? "", version: f.version },
    sub: `${where ? `${where} · ` : ""}${f.fileName} · version ${f.version} · ${f.status}`,
    editorSub: draft ? "saves to this filled copy" : `${f.status.toLowerCase()}, view only`,
    previewUrl: `/api/forms/filled/${f.id}/preview?v=${f.version}`, inlineUrl: `/api/forms/filled/${f.id}/content?inline=true&v=${f.version}`, downloadUrl: `/api/forms/filled/${f.id}/content`,
    uploadUrl: draft && can("forms.filled.edit") ? `/api/forms/filled/${f.id}/version` : null, uploadTo: "on this filled copy",
    strip: draft ? <><b>Preview.</b> {PREVIEW_NOTE} — it saves to this filled copy under the same name. The blank is never changed.</>
      : <><b>{f.lockedAt ? "Locked, completed record." : `${f.status}.`}</b> {f.lockedAt ? "It can be viewed, printed and downloaded. Nobody can change it." : "This copy is locked. Reopen it to change it."}</>,
    onSaved: load, filled: { id: f.id, workOrderNumber: f.workOrderNumber },
  }} />;
}

declare global { interface Window { DocsAPI?: { DocEditor: new (id: string, cfg: unknown) => { destroyEditor: () => void } } } }

function OfficeEditor({ fileId, query, editorUrl }: { fileId?: string; query?: string; editorUrl?: string }) {
  const [error, setError] = useState("");
  const holder = useRef<{ destroyEditor: () => void } | null>(null);
  useEffect(() => {
    let gone = false;
    api<EditorCfg>(editorUrl ?? `/api/files/${fileId}/editor${query ? `?${query}` : ""}`).then((c) => {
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
  }, [fileId, query, editorUrl]);
  return error ? <div className="fv-msg error">{error}</div> : <div className="fv-editor"><div id="torqd-full-editor" /></div>;
}
