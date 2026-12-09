import { useEffect } from "react";

type Item = { path: string; label: string };

/** Up and Down for the top bar. Changes are already saved by the time this closes. */
export function ArrangeTopBar({ items, onMove, onReset, canReset, onClose }: {
  items: Item[];
  onMove: (path: string, dir: -1 | 1) => void;
  onReset: () => void;
  canReset: boolean;
  onClose: () => void;
}) {
  useEffect(() => {
    const onKey = (e: KeyboardEvent) => { if (e.key === "Escape") onClose(); };
    window.addEventListener("keydown", onKey);
    return () => window.removeEventListener("keydown", onKey);
  }, [onClose]);

  return (
    <div className="modal-back" onClick={onClose}>
      <div className="modal rail-arrange" role="dialog" aria-modal="true" aria-labelledby="rail-order-title" onClick={(e) => e.stopPropagation()}>
        <h2 id="rail-order-title">Arrange the top bar</h2>
        <div className="modal-body">
          <p className="muted">Use Up and Down to change the order. The top bar and the phone menu both follow it. This is saved for you, in this browser.</p>
          <ol className="rail-order">
            {items.map((item, i) => (
              <li key={item.path}>
                <span className="name">{item.label}</span>
                <span className="moves">
                  <button type="button" className="btn" aria-label={`Move ${item.label} up`} disabled={i === 0} onClick={() => onMove(item.path, -1)}>Up</button>
                  <button type="button" className="btn" aria-label={`Move ${item.label} down`} disabled={i === items.length - 1} onClick={() => onMove(item.path, 1)}>Down</button>
                </span>
              </li>
            ))}
          </ol>
        </div>
        <div className="modal-actions rail-order-actions">
          <button type="button" className="rb" disabled={!canReset} onClick={onReset}>Put the usual order back</button>
          <button type="button" className="rb primary" onClick={onClose}>Done</button>
        </div>
      </div>
    </div>
  );
}
