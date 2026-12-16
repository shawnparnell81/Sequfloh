import { useState, type ReactNode } from "react";
import { Menu } from "./Menu";

type Props = {
  editing: boolean;
  isNew?: boolean;
  saving?: boolean;
  canEdit: boolean;
  canDelete: boolean;
  onEdit: () => void;
  onSave: () => void;
  onCancel: () => void;
  onDelete: () => Promise<void> | void;
  recordName: string;
  /** Why Delete is off, when it's off for a reason other than permission. */
  deleteReason?: string;
  /** A completed, locked record: Edit, Cancel and Delete are not offered at all. Print stays. */
  locked?: boolean;
  /** Extra actions for this record. When given, Print and Delete move under "More" with them. */
  more?: ReactNode;
};

const NO_PERMISSION = "You don't have permission. An Admin can grant it.";

/** Print, Edit and Delete in the same place on every record, with Cancel while editing. Leaving a record is the Back button. */
export function RecordBar(p: Props) {
  const [confirming, setConfirming] = useState(false);
  const [busy, setBusy] = useState(false);
  const remove = (className: string, label: string) => (
    <button type="button" className={className} onClick={() => setConfirming(true)} disabled={!p.canDelete || p.isNew || !!p.deleteReason}
      title={p.deleteReason ?? (p.canDelete ? undefined : NO_PERMISSION)}>{label}</button>
  );
  return (
    <div className="recordbar no-print" role="toolbar" aria-label="Record actions">
      {p.more === undefined && <button className="rb" onClick={() => window.print()} disabled={p.isNew}>Print</button>}
      {p.locked ? <span className="tag t-warn" title="Completed. Nobody can edit, delete or cancel it.">Locked, completed record</span> : p.editing ? (
        <button className="rb primary" onClick={p.onSave} disabled={p.saving}>{p.saving ? "Saving…" : "Save"}</button>
      ) : (
        <button className="rb" onClick={p.onEdit} disabled={!p.canEdit} title={p.canEdit ? undefined : NO_PERMISSION}>Edit</button>
      )}
      {!p.locked && (p.editing || p.isNew) && <button className="rb" onClick={p.onCancel}>Cancel</button>}
      {p.more === undefined ? !p.locked && remove("rb danger", "Delete") : (
        <Menu label="More" className="rb">
          <button type="button" onClick={() => window.print()}>Print</button>
          {p.more}
          {!p.locked && remove("danger-text", "Delete")}
        </Menu>
      )}

      {confirming && (
        <div className="modal-back" onClick={() => !busy && setConfirming(false)}>
          <div className="modal" role="dialog" aria-modal onClick={(e) => e.stopPropagation()}>
            <h2>Delete {p.recordName}?</h2>
            <p>This can't be undone.</p>
            <div className="modal-actions">
              <button className="rb" onClick={() => setConfirming(false)} disabled={busy}>Cancel</button>
              <button className="rb danger solid" disabled={busy} onClick={async () => {
                setBusy(true);
                try { await p.onDelete(); } finally { setBusy(false); setConfirming(false); }
              }}>{busy ? "Deleting…" : "Delete"}</button>
            </div>
          </div>
        </div>
      )}
    </div>
  );
}

/** Lists get Print too, so any screen can go to paper. */
export function PrintButton() {
  return <button className="btn ghost no-print" onClick={() => window.print()}>Print</button>;
}
