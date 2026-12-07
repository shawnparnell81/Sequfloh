import { useEffect, useState } from "react";
import { api } from "../../lib/api";
import { fileStem, withTypedName } from "../../lib/forms";
import type { WoCard } from "../../lib/wo";
import { Modal } from "../../components/Modal";

/** Start a filled copy (from a blank, or Copy to reuse from another filled copy). A reference and a work order are both optional. */
export function FillDialog({ title, note, fileName, onClose, onGo }: { title: string; note: string; fileName?: string; onClose: () => void; onGo: (body: { workOrderId: string | null; reference: string | null; fileName?: string | null }) => Promise<void> }) {
  const [reference, setReference] = useState("");
  const [name, setName] = useState(fileName ? fileStem(fileName) : "");
  const [wo, setWo] = useState("");
  const [orders, setOrders] = useState<WoCard[]>([]);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  useEffect(() => { api<WoCard[]>("/api/wo?status=open").then(setOrders).catch(() => setOrders([])); }, []);
  return (
    <Modal title={title} onClose={onClose}
      actions={<button className="rb primary" disabled={busy} onClick={async () => {
        if (fileName) {
          const check = withTypedName(fileName, name);
          if (check.error) { setError(check.error); return; }
        }
        setBusy(true);
        try { await onGo({ workOrderId: wo || null, reference: reference.trim() || null, fileName: fileName ? (name.trim() || null) : undefined }); } catch (e) { setError((e as Error).message); setBusy(false); }
      }}>{busy ? "Starting…" : "Start and open"}</button>}>
      {error && <div className="error">{error}</div>}
      <div className="fields">
        {fileName && <label>File name <small>Type any name, for example WO-VAL-2026-001 or TRP-2026-001. The {fileName.includes(".") ? "." + fileName.split(".").pop() : "original"} extension is kept.</small><input className="mono" value={name} onChange={(e) => setName(e.target.value)} autoFocus /></label>}
        <label>Reference <small>optional — a lot, serial or date, typed by you</small><input value={reference} onChange={(e) => setReference(e.target.value)} autoFocus={!fileName} /></label>
        <label>Work order <small>optional — the copy also lands on that order</small>
          <select value={wo} onChange={(e) => setWo(e.target.value)}>
            <option value="">Not on a work order</option>
            {orders.map((o) => <option key={o.id} value={o.id}>{o.number} · {o.title}</option>)}
          </select></label>
      </div>
      <p className="muted">{note}</p>
    </Modal>
  );
}

export function StatusStamp({ status }: { status: string }) {
  const tone = status === "Signed off" ? "ok" : status === "Submitted" ? "warn" : "draft";
  return <span className={`fstamp ${tone}`}>{status}</span>;
}
