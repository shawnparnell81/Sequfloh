import { useEffect, useState } from "react";

export type Toast = { id: number; text: string; tone: "ok" | "bad"; undo?: () => Promise<unknown> };

let seq = 0;
let items: Toast[] = [];
const listeners = new Set<(t: Toast[]) => void>();
const emit = () => listeners.forEach((l) => l(items));
const timers = new Map<number, ReturnType<typeof setTimeout>>();

export function dismiss(id: number) {
  clearTimeout(timers.get(id)); timers.delete(id);
  items = items.filter((t) => t.id !== id); emit();
}

/** A short message at the bottom of the screen. With `undo`, it offers an Undo button for a few seconds. */
export function toast(text: string, opts: { tone?: "ok" | "bad"; undo?: () => Promise<unknown> } = {}): number {
  const id = ++seq;
  items = [...items.slice(-2), { id, text, tone: opts.tone ?? "ok", undo: opts.undo }]; emit();
  timers.set(id, setTimeout(() => dismiss(id), opts.undo ? 8000 : 4000));
  return id;
}

export function Toaster() {
  const [list, setList] = useState(items);
  const [busy, setBusy] = useState<number | null>(null);
  useEffect(() => {
    listeners.add(setList);
    // The Toaster lives in the signed-in shell; leaving it (sign-out, expired session) drops every message so the next person never sees them.
    return () => { listeners.delete(setList); timers.forEach(clearTimeout); timers.clear(); items = []; };
  }, []);
  if (list.length === 0) return null;
  return (
    <div className="toasts no-print" role="status" aria-live="polite">
      {list.map((t) => (
        <div key={t.id} className={`toast t-${t.tone}`}>
          <span>{t.text}</span>
          {t.undo && (
            <button type="button" disabled={busy === t.id} onClick={async () => {
              setBusy(t.id);
              try { await t.undo!(); dismiss(t.id); toast("Undone."); }
              catch (e) { dismiss(t.id); toast((e as Error).message, { tone: "bad" }); }
              finally { setBusy(null); }
            }}>{busy === t.id ? "Undoing…" : "Undo"}</button>
          )}
          <button type="button" className="x" aria-label="Dismiss" onClick={() => dismiss(t.id)}>×</button>
        </div>
      ))}
    </div>
  );
}
