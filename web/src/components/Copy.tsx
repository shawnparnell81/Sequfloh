import { useState } from "react";

/** Copies a number to the clipboard, so nobody has to retype it. */
export function Copy({ value, label }: { value: string; label: string }) {
  const [done, setDone] = useState(false);
  return (
    <button type="button" className={`copy no-print${done ? " done" : ""}`} aria-label={`Copy ${label}`} title={done ? "Copied" : `Copy ${label}`}
      onClick={async (e) => {
        e.stopPropagation();
        try { await navigator.clipboard.writeText(value); setDone(true); setTimeout(() => setDone(false), 1500); } catch { /* the browser refused; the number is still on screen */ }
      }}>
      {done ? "✓ Copied" : "Copy"}
    </button>
  );
}
