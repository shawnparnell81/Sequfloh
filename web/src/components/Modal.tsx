import type { ReactNode } from "react";

/** One modal look everywhere. Clicking outside or Cancel closes it without saving. */
export function Modal({ title, onClose, children, actions, wide }: { title: string; onClose: () => void; children: ReactNode; actions?: ReactNode; wide?: boolean }) {
  return (
    <div className="modal-back" onClick={onClose}>
      <div className={`modal${wide ? " wide" : ""}`} role="dialog" aria-modal onClick={(e) => e.stopPropagation()}>
        <h2>{title}</h2>
        <div className="modal-body">{children}</div>
        <div className="modal-actions">
          <button type="button" className="rb" onClick={onClose}>Cancel</button>
          {actions}
        </div>
      </div>
    </div>
  );
}
