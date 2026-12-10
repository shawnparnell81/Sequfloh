import { useEffect, useRef, useState } from "react";
import { useNavigate } from "react-router-dom";
import { api, type SearchHit } from "../lib/api";
import { ScanDetector } from "../lib/scanner";
import { findScreens } from "../lib/screens";
import { useAuth } from "../lib/auth";
import { CameraScan } from "./CameraScan";
import { parseCommand, verbFits, VERB_LABEL, type WoVerb } from "../lib/commands";
import { useWoActions } from "../pages/wo/actions";
import { clockChanged } from "../lib/floor";
import type { WoDetail } from "../lib/wo";

type Hit = SearchHit & { run?: () => void };
import { readSaved, remember, savePins, togglePin, type Saved } from "../lib/recent";

function isEditable(el: Element | null) {
  if (!el) return false;
  const tag = el.tagName;
  return tag === "INPUT" || tag === "TEXTAREA" || tag === "SELECT" || (el as HTMLElement).isContentEditable;
}

/** One bar for typing or scanning. Ctrl K focuses it; a scanner works from anywhere on the page. */
export function SearchBar() {
  const [q, setQ] = useState("");
  const [hits, setHits] = useState<Hit[]>([]);
  const [open, setOpen] = useState(false);
  const [camera, setCamera] = useState(false);
  const [note, setNote] = useState("");
  const input = useRef<HTMLInputElement>(null);
  const hitsFor = useRef("");
  const navigate = useNavigate();
  const { can, state } = useAuth();
  const me = state.status === "signedIn" ? state.me : null;
  const [pins, setPins] = useState<Saved[]>([]);
  const [recent, setRecent] = useState<Saved[]>([]);
  useEffect(() => { setPins(me ? readSaved("pins", me.id) : []); setRecent(me ? readSaved("recent", me.id) : []); }, [me?.id]);
  const pin = (h: Saved) => { if (!me) return; const next = togglePin(pins, h); setPins(next); savePins(me.id, next); };
  const fail = (m: string) => { setNote(m); setHits([]); setOpen(true); };
  const { ask, post, dialog } = useWoActions(() => clockChanged(), fail);

  const doVerb = async (verb: WoVerb, h: SearchHit) => {
    const id = h.path.split("/").pop()!;
    setOpen(false); setQ("");
    if (verb === "print") { window.open(`/view/wo/${id}/traveler`, `trav-${id}`); return; }
    if (verb === "edit") { navigate(`/work-orders/${id}?edit=1`); return; }
    if (verb === "start" || verb === "stop" || verb === "resume") { await post({ id, number: h.title }, verb); return; }
    try {
      const wo = await api<WoDetail>(`/api/wo/${id}`);
      ask(verb, { id, number: wo.number, kind: wo.kind });
    } catch (e) { fail((e as Error).message); }
  };

  /** "close WO-1234": the matching orders this person may do that to, best match first. */
  const commandHits = async (term: string): Promise<Hit[]> => {
    const cmd = parseCommand(term);
    if (!cmd || !can("wo.view")) return [];
    const found = await api<SearchHit[]>(`/api/search?q=${encodeURIComponent(cmd.target)}`).catch(() => [] as SearchHit[]);
    // Typing an exact order number means that order only; a near match never stands in for it.
    const orders = found.filter((h) => h.kind === "wo");
    const named = orders.some((h) => h.exact) ? orders.filter((h) => h.exact) : orders;
    return named.filter((h) => verbFits(cmd.verb, h.detail.split(" · ")[0], can)).slice(0, 4)
      .map((h) => ({ ...h, kind: "action", title: `${VERB_LABEL[cmd.verb]} ${h.title}`, exact: false, run: () => doVerb(cmd.verb, h) }));
  };

  const run = async (term: string, fromScan = false) => {
    const t = term.trim();
    if (!t) { setHits([]); return; }
    const [found, actions] = await Promise.all([
      api<SearchHit[]>(`/api/search?q=${encodeURIComponent(t)}`).catch(() => [] as SearchHit[]),
      fromScan ? Promise.resolve([] as Hit[]) : commandHits(t),
    ]);
    const exact = found.filter((h) => h.exact);
    if (fromScan && exact.length === 1) {
      navigate(exact[0].path);
      setOpen(false);
      setQ("");
      return;
    }
    hitsFor.current = t;
    setHits(fromScan ? found : [...actions, ...findScreens(t, can, 3), ...found.filter((h) => h.kind !== "page"), ...findScreens(t, can).slice(3)]);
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

  const go = (h: Hit | Saved) => {
    if ("run" in h && h.run) { h.run(); return; }
    if (me && h.kind !== "page") { remember(me.id, h); setRecent(readSaved("recent", me.id)); }
    navigate(h.path); setOpen(false); setQ("");
  };
  const pinnable = (h: Hit | Saved) => h.kind !== "page" && h.kind !== "action";
  const row = (h: Hit | Saved, k: string) => {
    const on = pins.some((p) => p.path === h.path);
    return (
      <div className="hit-row" key={k}>
        <button className="hit" onMouseDown={(e) => e.preventDefault()} onClick={() => go(h)}>
          <span className={`kind k-${h.kind}`}>{h.kind}</span>
          <span className="hit-title">{h.title}</span>
          {h.detail && <span className="hit-detail">{h.detail}</span>}
        </button>
        {pinnable(h) && <button type="button" className={`hit-pin${on ? " on" : ""}`} aria-pressed={on} aria-label={on ? `Unpin ${h.title}` : `Pin ${h.title}`} title={on ? "Unpin" : "Pin"}
          onMouseDown={(e) => e.preventDefault()} onClick={() => pin(h)}>{on ? "★" : "☆"}</button>}
      </div>
    );
  };
  const recentOnly = recent.filter((r) => !pins.some((p) => p.path === r.path));

  return (
    <div className="scanbar">
      <span className="bc" aria-hidden><i /><i /><i /><i /><i /><i /><i /></span>
      <input ref={input} type="search" value={q} placeholder="Search, scan, or type “close WO-…”" aria-label="Scan or search"
        onChange={(e) => setQ(e.target.value)} onFocus={() => setOpen(true)}
        onBlur={() => setTimeout(() => setOpen(false), 150)}
        onKeyDown={(e) => {
          if (e.key === "Enter") {
            // Results still on screen may be for what was typed before; Enter never runs an action from those.
            const fresh = hits.filter((h) => !h.run || hitsFor.current === q.trim());
            const exact = fresh.filter((h) => h.exact);
            if (exact.length === 1) go(exact[0]);
            else if (fresh.length > 0) go(fresh[0]);
            else run(q, true);
          }
          if (e.key === "Escape") setOpen(false);
        }} />
      <button className="cam" title="Scan with camera" aria-label="Scan with camera" onClick={() => setCamera(true)}>◉</button>
      <kbd>Ctrl K</kbd>
      {open && q && (hits.length > 0 || note) && (
        <div className="hits">
          {note && <div className="hit-note">{note}</div>}
          {hits.map((h) => row(h, h.kind + h.path))}
        </div>
      )}
      {open && !q && (pins.length > 0 || recentOnly.length > 0) && (
        <div className="hits">
          {pins.length > 0 && <div className="hit-group">Pinned</div>}
          {pins.map((h) => row(h, "p" + h.path))}
          {recentOnly.length > 0 && <div className="hit-group">Recent</div>}
          {recentOnly.map((h) => row(h, "r" + h.path))}
        </div>
      )}
      {dialog}
      {camera && <CameraScan onClose={() => setCamera(false)} onCode={(c) => { setCamera(false); setQ(c); run(c, true); }} />}
    </div>
  );
}
