import { useEffect, useState } from "react";
import { api } from "../../lib/api";
import type { WoCard } from "../../lib/wo";
import { Modal } from "../../components/Modal";

/** Start a filled copy (from a blank, or Copy to reuse from another filled copy). A reference and a work order are both optional. */
export function FillDialog({ title, note, onClose, onGo }: { title: string; note: string; onClose: () => void; onGo: (body: { workOrderId: string | null; reference: string | null }) => Promise<void> }) {
  const [reference, setReference] = useState("");
  const [wo, setWo] = useState("");
  const [orders, setOrders] = useState<WoCard[]>([]);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  useEffect(() => { api<WoCard[]>("/api/wo?status=open").then(setOrders).catch(() => setOrders([])); }, []);
  return (
    <Modal title={title} onClose={onClose}
      actions={<button className="rb primary" disabled={busy} onClick={async () => {
        setBusy(true);
        try { await onGo({ workOrderId: wo || null, reference: reference.trim() || null }); } catch (e) { setError((e as Error).message); setBusy(false); }
      }}>{busy ? "Starting…" : "Start and open"}</button>}>
      {error && <div className="error">{error}</div>}
      <div className="fields">
        <label>Reference <small>optional — a lot, serial or date, typed by you</small><input value={reference} onChange={(e) => setReference(e.target.value)} autoFocus /></label>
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
