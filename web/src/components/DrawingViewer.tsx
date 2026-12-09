import { useEffect, useRef, useState, type PointerEvent as RPointerEvent } from "react";
// The legacy build carries polyfills; the standard one fails to load on browsers older than about 2024 (e.g. iOS 17).
import * as pdfjs from "pdfjs-dist/legacy/build/pdf.mjs";
import workerUrl from "pdfjs-dist/legacy/build/pdf.worker.min.mjs?url";
import type { MarkupRec } from "../lib/eng";

pdfjs.GlobalWorkerOptions.workerSrc = workerUrl;

export type Tool = "none" | "pen" | "box" | "note";
type NewMark = { page: number; kind: "pen" | "box" | "note"; geometry: number[]; text?: string };

/**
 * Shows a drawing file (PDF pages or an image) with redline marks on a separate layer above it.
 * Marks are stored as fractions of the page, so they stay in place at any size. The file itself is never changed.
 */
export function DrawingViewer({ src, kind, marks, tool, onAdd, onSelect, selectedId, zoom }: {
  src: string; kind: "pdf" | "image" | "none";
  marks: MarkupRec[]; tool: Tool;
  onAdd: (m: NewMark) => void; onSelect: (id: string | null) => void; selectedId: string | null;
  /** 1 = fit the width of the space; 2 = twice that, scrolled. Pages re-render sharp at each step. */
  zoom?: number;
}) {
  const [pages, setPages] = useState<{ w: number; h: number }[]>([]);
  const [error, setError] = useState("");
  const holder = useRef<HTMLDivElement>(null);
  const docRef = useRef<pdfjs.PDFDocumentProxy | null>(null);

  useEffect(() => {
    if (kind !== "pdf") return;
    let gone = false;
    setPages([]); setError("");
    const task = pdfjs.getDocument({ url: src, withCredentials: true });
    task.promise.then(async (doc) => {
      if (gone) return;
      docRef.current = doc;
      const sizes = [];
      for (let i = 1; i <= Math.min(doc.numPages, 50); i++) {
        const p = await doc.getPage(i);
        const v = p.getViewport({ scale: 1 });
        sizes.push({ w: v.width, h: v.height });
      }
      if (!gone) setPages(sizes);
    }).catch(() => !gone && setError("This PDF couldn't be shown. Download it to open it."));
    return () => { gone = true; task.destroy(); docRef.current = null; };
  }, [src, kind]);

  if (kind === "none") return <div className="preview-note">No in-browser view for this file type. Download it to open it in its own program.</div>;
  if (error) return <div className="preview-note">{error}</div>;

  return (
    <div className="viewer" ref={holder} style={zoom && zoom !== 1 ? { width: `${zoom * 100}%` } : undefined}>
      {kind === "image" && (
        <PageLayer page={1} aspect={null} marks={marks} tool={tool} onAdd={onAdd} onSelect={onSelect} selectedId={selectedId}>
          <img src={src} alt="Drawing" className="viewer-img" draggable={false} />
        </PageLayer>
      )}
      {kind === "pdf" && pages.map((s, i) => (
        <PageLayer key={i} page={i + 1} aspect={s.h / s.w} marks={marks} tool={tool} onAdd={onAdd} onSelect={onSelect} selectedId={selectedId}>
          <PdfCanvas key={zoom ?? 1} doc={docRef} page={i + 1} />
        </PageLayer>
      ))}
      {kind === "pdf" && pages.length === 0 && <div className="busy">Opening drawing…</div>}
    </div>
  );
}

function PdfCanvas({ doc, page }: { doc: React.RefObject<pdfjs.PDFDocumentProxy | null>; page: number }) {
  const ref = useRef<HTMLCanvasElement>(null);
  useEffect(() => {
    let task: { cancel: () => void } | null = null;
    (async () => {
      const d = doc.current; const c = ref.current;
      if (!d || !c) return;
      const p = await d.getPage(page);
      const width = c.parentElement?.clientWidth ?? 1000;
      const base = p.getViewport({ scale: 1 });
      const scale = (width / base.width) * Math.min(window.devicePixelRatio || 1, 2);
      const v = p.getViewport({ scale });
      c.width = v.width; c.height = v.height;
      const r = p.render({ canvasContext: c.getContext("2d")!, viewport: v, canvas: c });
      task = r;
      await r.promise.catch(() => undefined);
    })();
    return () => task?.cancel();
  }, [doc, page]);
  return <canvas ref={ref} className="viewer-canvas" />;
}

function PageLayer({ page, aspect, marks, tool, onAdd, onSelect, selectedId, children }: {
  page: number; aspect: number | null; marks: MarkupRec[]; tool: Tool;
  onAdd: (m: NewMark) => void; onSelect: (id: string | null) => void; selectedId: string | null; children: React.ReactNode;
}) {
  const box = useRef<HTMLDivElement>(null);
  const [live, setLive] = useState<number[] | null>(null);
  const pt = (e: RPointerEvent) => {
    const r = box.current!.getBoundingClientRect();
    const clamp = (v: number) => Math.min(1, Math.max(0, v));
    return [clamp((e.clientX - r.left) / r.width), clamp((e.clientY - r.top) / r.height)];
  };
  const down = (e: RPointerEvent) => {
    if (tool === "none") return;
    e.preventDefault();
    const [x, y] = pt(e);
    if (tool === "note") {
      const text = window.prompt("Note text");
      if (text && text.trim()) onAdd({ page, kind: "note", geometry: [x, y], text: text.trim() });
      return;
    }
    (e.target as Element).setPointerCapture(e.pointerId);
    setLive(tool === "pen" ? [x, y] : [x, y, x, y]);
  };
  const move = (e: RPointerEvent) => {
    if (!live) return;
    const [x, y] = pt(e);
    setLive(tool === "pen" ? (live.length < 3998 ? [...live, x, y] : live) : [live[0], live[1], x, y]);
  };
  const up = () => {
    if (!live) return;
    if (tool === "pen" && live.length >= 4) onAdd({ page, kind: "pen", geometry: live.map(round) });
    if (tool === "box") {
      const [x1, y1, x2, y2] = live;
      const g = [Math.min(x1, x2), Math.min(y1, y2), Math.abs(x2 - x1), Math.abs(y2 - y1)];
      if (g[2] > 0.005 && g[3] > 0.005) onAdd({ page, kind: "box", geometry: g.map(round) });
    }
    setLive(null);
  };
  const mine = marks.filter((m) => m.page === page);
  return (
    <div className={`page-layer tool-${tool}`} ref={box} style={aspect ? { aspectRatio: `1 / ${aspect}` } : undefined}>
      {children}
      <svg className="marks" viewBox="0 0 1 1" preserveAspectRatio="none" onPointerDown={down} onPointerMove={move} onPointerUp={up}>
        {mine.map((m) => m.kind === "pen" ? (
          <polyline key={m.id} points={pairs(m.geometry)} stroke={m.color} className={`mk ${selectedId === m.id ? "sel" : ""}`} onPointerDown={(e) => { if (tool === "none") { e.stopPropagation(); onSelect(m.id); } }} />
        ) : m.kind === "box" ? (
          <rect key={m.id} x={m.geometry[0]} y={m.geometry[1]} width={m.geometry[2]} height={m.geometry[3]} stroke={m.color} className={`mk ${selectedId === m.id ? "sel" : ""}`} onPointerDown={(e) => { if (tool === "none") { e.stopPropagation(); onSelect(m.id); } }} />
        ) : null)}
        {live && tool === "pen" && <polyline points={pairs(live)} stroke="#e0261b" className="mk live" />}
        {live && tool === "box" && <rect x={Math.min(live[0], live[2])} y={Math.min(live[1], live[3])} width={Math.abs(live[2] - live[0])} height={Math.abs(live[3] - live[1])} stroke="#e0261b" className="mk live" />}
      </svg>
      {mine.filter((m) => m.kind === "note").map((m, i) => (
        <button key={m.id} className={`note-pin ${selectedId === m.id ? "sel" : ""}`} style={{ left: `${m.geometry[0] * 100}%`, top: `${m.geometry[1] * 100}%` }}
          onClick={() => onSelect(m.id)} title={m.text ?? ""}>
          <b>{i + 1}</b><span>{m.text}</span>
        </button>
      ))}
    </div>
  );
}

const round = (v: number) => Math.round(v * 10000) / 10000;
const pairs = (g: number[]) => { const out: string[] = []; for (let i = 0; i + 1 < g.length; i += 2) out.push(`${g[i]},${g[i + 1]}`); return out.join(" "); };
