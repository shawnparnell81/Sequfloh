import { useEffect, useRef, useState, type ReactNode } from "react";

/** A button that opens a short list of actions. Closes on a pick, a click elsewhere or Escape. */
export function Menu({ label, children, className = "btn", align = "right" }: { label: ReactNode; children: ReactNode; className?: string; align?: "left" | "right" }) {
  const [open, setOpen] = useState(false);
  const box = useRef<HTMLDivElement>(null);
  useEffect(() => {
    if (!open) return;
    const away = (e: MouseEvent) => { if (!box.current?.contains(e.target as Node)) setOpen(false); };
    const key = (e: KeyboardEvent) => { if (e.key === "Escape") setOpen(false); };
    document.addEventListener("mousedown", away);
    document.addEventListener("keydown", key);
    return () => { document.removeEventListener("mousedown", away); document.removeEventListener("keydown", key); };
  }, [open]);
  return (
    <div className="menu" ref={box}>
      <button type="button" className={className} aria-haspopup="menu" aria-expanded={open} onClick={() => setOpen((o) => !o)}>{label} <span aria-hidden>▾</span></button>
      {open && <div className={`menu-list ${align}`} role="menu" onClick={(e) => { if ((e.target as HTMLElement).closest("button, a")) setOpen(false); }}>{children}</div>}
    </div>
  );
}
