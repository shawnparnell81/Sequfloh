import { useEffect, useRef, useState } from "react";
import { useNavigate } from "react-router-dom";
import { api, type SearchHit } from "../lib/api";
import { ScanDetector } from "../lib/scanner";
import { adminPages, stations } from "../lib/stations";
import { useAuth } from "../lib/auth";
import { CameraScan } from "./CameraScan";

function isEditable(el: Element | null) {
  if (!el) return false;
  const tag = el.tagName;
  return tag === "INPUT" || tag === "TEXTAREA" || tag === "SELECT" || (el as HTMLElement).isContentEditable;
}

/** One bar for typing or scanning. Ctrl K focuses it; a scanner works from anywhere on the page. */
export function SearchBar() {
  const [q, setQ] = useState("");
  const [hits, setHits] = useState<SearchHit[]>([]);
  const [open, setOpen] = useState(false);
  const [camera, setCamera] = useState(false);
  const [note, setNote] = useState("");
  const input = useRef<HTMLInputElement>(null);
  const navigate = useNavigate();
  const { can } = useAuth();

  const pageHits = (term: string): SearchHit[] => {
    const t = term.toLowerCase();
    const pages = [
      ...stations.map((s) => ({ path: s.path, label: s.title })),
      ...adminPages.filter((a) => a.perms.some(can)).map((a) => ({ path: a.path, label: `Admin · ${a.label}` })),
    ];
    return pages.filter((p) => p.label.toLowerCase().includes(t))
      .map((p) => ({ kind: "page", title: p.label, detail: "Go to page", path: p.path, exact: false }));
  };

  const run = async (term: string, fromScan = false) => {
    const t = term.trim();
    if (!t) { setHits([]); return; }
    const found = await api<SearchHit[]>(`/api/search?q=${encodeURIComponent(t)}`).catch(() => [] as SearchHit[]);
    const exact = found.filter((h) => h.exact);
    if (fromScan && exact.length === 1) {
      navigate(exact[0].path);
      setOpen(false);
      setQ("");
      return;
    }
    setHits([...found, ...(fromScan ? [] : pageHits(t))]);
    setNote(fromScan && found.length === 0 ? `Nothing matches scan "${t}".` : "");
    setOpen(true);
  };

  useEffect(() => {
    const id = setTimeout(() => { if (q) run(q); else { setHits([]); setNote(""); } }, 180);
    return () => clearTimeout(id);
  }, [q]);

  useEffect(() => {
    const detector = new ScanDetector();
    const onKey = (e: KeyboardEvent) => {
      if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === "k") {
        e.preventDefault();
        input.current?.focus();
        return;
      }
      if (isEditable(document.activeElement)) return;
      const code = detector.feed(e.key, performance.now());
      if (code) {
        setQ(code);
        run(code, true);
      }
    };
    window.addEventListener("keydown", onKey);
    return () => window.removeEventListener("keydown", onKey);
  }, []);

  const go = (h: SearchHit) => { navigate(h.path); setOpen(false); setQ(""); };

  return (
    <div className="scanbar">
      <span className="bc" aria-hidden><i /><i /><i /><i /><i /><i /><i /></span>
      <input ref={input} type="search" value={q} placeholder="Scan barcode or search all" aria-label="Scan or search"
        onChange={(e) => setQ(e.target.value)} onFocus={() => q && setOpen(true)}
        onBlur={() => setTimeout(() => setOpen(false), 150)}
        onKeyDown={(e) => {
          if (e.key === "Enter") {
            const exact = hits.filter((h) => h.exact);
            if (exact.length === 1) go(exact[0]);
            else if (hits.length > 0) go(hits[0]);
            else run(q, true);
          }
          if (e.key === "Escape") setOpen(false);
        }} />
      <button className="cam" title="Scan with camera" aria-label="Scan with camera" onClick={() => setCamera(true)}>◉</button>
      <kbd>Ctrl K</kbd>
      {open && (hits.length > 0 || note) && (
        <div className="hits">
          {note && <div className="hit-note">{note}</div>}
          {hits.map((h) => (
            <button key={h.kind + h.path} className="hit" onMouseDown={(e) => e.preventDefault()} onClick={() => go(h)}>
              <span className={`kind k-${h.kind}`}>{h.kind}</span>
              <span className="hit-title">{h.title}</span>
              {h.detail && <span className="hit-detail">{h.detail}</span>}
            </button>
          ))}
        </div>
      )}
      {camera && <CameraScan onClose={() => setCamera(false)} onCode={(c) => { setCamera(false); setQ(c); run(c, true); }} />}
    </div>
  );
}
