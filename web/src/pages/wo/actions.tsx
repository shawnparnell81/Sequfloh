import { useState, type ReactNode } from "react";
import { useNavigate } from "react-router-dom";
import { api } from "../../lib/api";
import { Modal } from "../../components/Modal";

type Target = { id: string; number: string };
type Ask = { kind: "hold" | "close" | "cancel" | "delete" | "signoff"; wo: Target };

const COPY: Record<Ask["kind"], { title: (n: string) => string; label?: string; required?: boolean; button: string; tone: string; note?: string }> = {
  hold: { title: (n) => `Put ${n} on hold`, label: "Reason", required: true, button: "Put on hold", tone: "primary", note: "Every clock running on it stops." },
  close: { title: (n) => `Close ${n}`, label: "Closing note (optional)", button: "Close order", tone: "approve", note: "You'll be recorded as the closer. Every clock running on it stops." },
  cancel: { title: (n) => `Cancel ${n}`, label: "Reason", required: true, button: "Cancel order", tone: "danger solid", note: "The order stays on record as cancelled. Every clock running on it stops." },
  delete: { title: (n) => `Delete ${n}?`, button: "Delete", tone: "danger solid", note: "Its parts list, filled forms and attachments go with it. This can't be undone. Orders with time logged can only be cancelled." },
  signoff: { title: (n) => `Sign off ${n}`, label: "Note (optional)", button: "Sign off", tone: "approve", note: "Your name and the time are recorded." },
};

/** The confirm-and-reason dialogs every work order action shares, on the board and on the record. */
export function useWoActions(onDone: (kind: Ask["kind"]) => void, onError: (m: string) => void): { ask: (kind: Ask["kind"], wo: Target) => void; post: (wo: Target, verb: string) => Promise<void>; dialog: ReactNode } {
  const [a, setA] = useState<Ask | null>(null);
  const [text, setText] = useState("");
  const [busy, setBusy] = useState(false);
  const navigate = useNavigate();

  const post = async (wo: Target, verb: string) => {
    try { await api(`/api/wo/${wo.id}/${verb}`, { method: "POST" }); onDone("hold"); } catch (e) { onError((e as Error).message); }
  };

  const run = async () => {
    if (!a) return;
    setBusy(true);
    try {
      if (a.kind === "delete") { await api(`/api/wo/${a.wo.id}`, { method: "DELETE" }); navigate("/work-orders"); }
      else await api(`/api/wo/${a.wo.id}/${a.kind}`, { method: "POST", body: { reason: text.trim() || null } });
      const k = a.kind; setA(null); onDone(k);
    } catch (e) { onError((e as Error).message); setA(null); } finally { setBusy(false); }
  };

  const c = a ? COPY[a.kind] : null;
  const dialog = a && c ? (
    <Modal title={c.title(a.wo.number)} onClose={() => !busy && setA(null)}
      actions={<button className={`rb ${c.tone}`} disabled={busy || (c.required && !text.trim())} onClick={run}>{busy ? "Working…" : c.button}</button>}>
      {c.note && <p className="muted">{c.note}</p>}
      {c.label && <label>{c.label}<textarea rows={3} value={text} onChange={(e) => setText(e.target.value)} autoFocus /></label>}
    </Modal>
  ) : null;

  return { ask: (kind, wo) => { setText(""); setA({ kind, wo }); }, post, dialog };
}
