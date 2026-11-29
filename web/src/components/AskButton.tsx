import { useEffect, useRef, useState } from "react";
import { api, type AppConfig } from "../lib/api";
import { ASK_POS_KEY, clampPos, isDrag, parsePos, type Pos } from "../lib/position";

const SIZE = { w: 132, h: 48 };

/** Floating Ask button. Drag it anywhere; it stays where it's dropped on this device. */
export function AskButton() {
  const [pos, setPos] = useState<Pos>(() => {
    const view = { w: window.innerWidth, h: window.innerHeight };
    return clampPos(parsePos(localStorage.getItem(ASK_POS_KEY)) ?? { x: view.w - SIZE.w - 28, y: view.h - SIZE.h - 28 }, SIZE, view);
  });
  const [open, setOpen] = useState(false);
  const [config, setConfig] = useState<AppConfig | null>(null);
  const drag = useRef<{ start: Pos; origin: Pos; moved: boolean } | null>(null);

  useEffect(() => {
    const onResize = () => setPos((p) => clampPos(p, SIZE, { w: window.innerWidth, h: window.innerHeight }));
    window.addEventListener("resize", onResize);
    return () => window.removeEventListener("resize", onResize);
  }, []);

  useEffect(() => { if (open && !config) api<AppConfig>("/api/config").then(setConfig).catch(() => undefined); }, [open, config]);

  return (
    <>
      <button className="ask-float no-print" style={{ left: pos.x, top: pos.y }} aria-label="Ask (drag to move)"
        onPointerDown={(e) => {
          (e.target as HTMLElement).setPointerCapture(e.pointerId);
          drag.current = { start: { x: e.clientX, y: e.clientY }, origin: pos, moved: false };
        }}
        onPointerMove={(e) => {
          const d = drag.current;
          if (!d) return;
          const now = { x: e.clientX, y: e.clientY };
          if (!d.moved && !isDrag(d.start, now)) return;
          d.moved = true;
          setPos(clampPos({ x: d.origin.x + now.x - d.start.x, y: d.origin.y + now.y - d.start.y }, SIZE, { w: window.innerWidth, h: window.innerHeight }));
        }}
        onPointerUp={() => {
          const d = drag.current;
          drag.current = null;
          if (d?.moved) setPos((p) => { localStorage.setItem(ASK_POS_KEY, JSON.stringify(p)); return p; });
          else setOpen((o) => !o);
        }}>
        <span className="grip" aria-hidden><i /><i /><i /><i /><i /><i /></span>✦ ASK
      </button>
      {open && (
        <div className="ask-panel no-print" style={{ left: Math.min(pos.x, window.innerWidth - 340), top: Math.max(8, pos.y - 190) }}>
          <div className="ask-head">Ask <button className="x" onClick={() => setOpen(false)} aria-label="Close">×</button></div>
          {config === null ? null : config.assistant.enabled ? (
            <p>Ask is set up. Answers arrive in a later phase.</p>
          ) : (
            <p>Ask is off. It turns on when an Admin adds an assistant key to the server settings. A daily limit keeps it free.</p>
          )}
        </div>
      )}
    </>
  );
}
