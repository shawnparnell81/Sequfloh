import { useRef, useState, type ReactNode } from "react";
import { useNavigate } from "react-router-dom";
import { api } from "../../lib/api";
import { Modal } from "../../components/Modal";
import { useAuth } from "../../lib/auth";
import { toast } from "../../lib/toast";
import { celebrate } from "../../lib/celebrate";

/** filledForm is only known where the whole order is loaded; the shop floor board leaves it out and gets no form warning. */
type Target = { id: string; number: string; kind?: string; status?: string; filledForm?: { version: number } | null };
type Ask = { kind: "hold" | "close" | "cancel" | "delete" | "signoff" | "fai-concession" | "fai-reject"; wo: Target };

/** The only concession reasons the person closing an FAI order may use. Anything else that fails goes to engineering review. */
export const TECH_CONCESSIONS = ["Paint thickness", "Hardware code"];

const COPY: Record<Ask["kind"], { title: (n: string) => string; label?: string; required?: boolean; button: string; tone: string; note?: string }> = {
  hold: { title: (n) => `Put ${n} on hold`, label: "Reason", required: true, button: "Put on hold", tone: "primary", note: "Every clock running on it stops." },
  close: { title: (n) => `Close ${n}`, label: "Closing note (optional)", button: "Close order", tone: "approve", note: "You'll be recorded as the closer. Every clock running on it stops." },
  cancel: { title: (n) => `Cancel ${n}`, label: "Reason", required: true, button: "Cancel order", tone: "danger solid", note: "The order stays on record as cancelled. Every clock running on it stops." },
  delete: { title: (n) => `Delete ${n}?`, button: "Delete", tone: "danger solid", note: "Its parts list, filled forms and attachments go with it. This can't be undone. Orders with time logged can only be cancelled." },
  signoff: { title: (n) => `Sign off ${n}`, label: "Note (optional)", button: "Sign off", tone: "approve", note: "Your name and the time are recorded." },
  "fai-concession": { title: (n) => `Pass ${n} with concession`, label: "Note", required: true, button: "Pass with concession", tone: "approve", note: "This closes the order with the concession recorded. Your name and the time are recorded." },
  "fai-reject": { title: (n) => `Not accepted: ${n}`, label: "Note", required: true, button: "Not accepted", tone: "danger solid", note: "The order stays listed as not accepted, with your note." },
};

/** The confirm-and-reason dialogs every work order action shares, on the board and on the record. */
export function useWoActions(onDone: (kind: Ask["kind"]) => void, onError: (m: string) => void): { ask: (kind: Ask["kind"], wo: Target) => void; post: (wo: Target, verb: string) => Promise<void>; dialog: ReactNode } {
  const [a, setA] = useState<Ask | null>(null);
  const [text, setText] = useState("");
  const [busy, setBusy] = useState(false);
  const [result, setResult] = useState("");
  const [reason, setReason] = useState("");
  const navigate = useNavigate();
  const { can } = useAuth();
  const latestDone = useRef(onDone);
  latestDone.current = onDone;
  const again = (wo: Target, path: string, method = "POST") => async () => { await api(`/api/wo/${wo.id}${path}`, { method }); latestDone.current("hold"); };

  const post = async (wo: Target, verb: string) => {
    try {
      await api(`/api/wo/${wo.id}/${verb}`, { method: "POST" }); onDone("hold");
      if (verb === "resume") toast(`${wo.number} is back in work.`);
      else if (verb === "reopen") toast(`Reopened ${wo.number}.`);
    } catch (e) { onError((e as Error).message); }
  };

  const confirmDone = (k: Ask["kind"], wo: Target) => {
    const worker = can("wo.work") || can("wo.edit");
    // Reopen puts an order back in work, so a held order would lose its hold; no Undo for those.
    const reopenable = can("wo.close") && wo.status !== "On hold";
    if (k === "hold") toast(`Put ${wo.number} on hold.`, { undo: worker ? again(wo, "/resume") : undefined });
    else if (k === "close") toast(`Closed ${wo.number}.`, { undo: reopenable ? again(wo, "/reopen") : undefined });
    else if (k === "cancel") toast(`Cancelled ${wo.number}.`, { undo: reopenable ? again(wo, "/reopen") : undefined });
    else if (k === "signoff") toast(`Signed off ${wo.number}.`, { undo: can("wo.signoff") ? again(wo, "/signoff", "DELETE") : undefined });
    else if (k === "delete") toast(`Deleted ${wo.number}.`);
    else toast(k === "fai-concession" ? `${wo.number} passed with concession.` : `${wo.number} marked not accepted.`);
  };

  const run = async () => {
    if (!a) return;
    setBusy(true);
    try {
      if (a.kind === "delete") { await api(`/api/wo/${a.wo.id}`, { method: "DELETE" }); navigate("/work-orders"); }
      else if (a.kind === "fai-concession" || a.kind === "fai-reject") await api(`/api/wo/${a.wo.id}/fai-decision`, { method: "POST", body: { decision: a.kind === "fai-concession" ? "concession" : "not-accepted", note: text.trim() } });
      else if (a.kind === "close" && a.wo.kind === "fai") await api(`/api/wo/${a.wo.id}/close`, { method: "POST", body: { reason: text.trim() || null, faiResult: result, concessionReason: result === "Fail" && reason ? reason : null } });
      else await api(`/api/wo/${a.wo.id}/${a.kind}`, { method: "POST", body: { reason: text.trim() || null } });
      const k = a.kind; const wo = a.wo; setA(null); onDone(k); confirmDone(k, wo);
      if (k === "close" && (wo.kind !== "fai" || result === "Pass")) celebrate(wo.kind === "fai" ? "FAI passed" : "Closed");
      else if (k === "fai-concession") celebrate("Passed");
    } catch (e) { onError((e as Error).message); setA(null); } finally { setBusy(false); }
  };

  const c = a ? COPY[a.kind] : null;
  const faiClose = a?.kind === "close" && a.wo.kind === "fai";
  const concession = faiClose && result === "Fail" && !!reason;
  // A reminder only: closing a Pass without a saved filled form is still allowed.
  const formWarning = faiClose && result === "Pass" && a?.wo.filledForm !== undefined
    ? (!a.wo.filledForm ? "No filled validation form has been started on this order." : a.wo.filledForm.version <= 1 ? "The validation form hasn't been saved yet." : null) : null;
  const dialog = a && c ? (
    <Modal title={c.title(a.wo.number)} onClose={() => !busy && setA(null)}
      actions={<button className={`rb ${faiClose && result === "Fail" && !reason ? "primary" : c.tone}`}
        disabled={busy || (c.required && !text.trim()) || (faiClose && (!result || (concession && !text.trim())))} onClick={run}>
        {busy ? "Working…" : faiClose ? (result === "Fail" ? (reason ? "Pass with concession" : "Send to engineering review") : c.button) : c.button}</button>}>
      {c.note && <p className="muted">{c.note}</p>}
      {faiClose && (
        <>
          <label>Result<select value={result} onChange={(e) => { setResult(e.target.value); setReason(""); }} autoFocus>
            <option value="">Pick Pass or Fail…</option><option value="Pass">Pass</option><option value="Fail">Fail</option>
          </select></label>
          {formWarning && <div className="note-box" role="alert">{formWarning} Fill it in and save it first, or close anyway if that's intended.</div>}
          {result === "Fail" && (
            <label>Concession reason
              <select value={reason} onChange={(e) => setReason(e.target.value)}>
                <option value="">None, send to FAI Engineering Review</option>
                {TECH_CONCESSIONS.map((r) => <option key={r} value={r}>{r}</option>)}
              </select>
              <small className="hint">Only paint thickness or hardware code can be passed with a concession here. Any other failure goes to the FAI Engineering Review list on the Shop Floor.</small>
            </label>
          )}
        </>
      )}
      {c.label && <label>{faiClose ? (concession ? "Concession note (required)" : c.label) : c.label}<textarea rows={3} value={text} onChange={(e) => setText(e.target.value)} autoFocus={!faiClose} /></label>}
    </Modal>
  ) : null;

  return { ask: (kind, wo) => { setText(""); setResult(""); setReason(""); setA({ kind, wo }); }, post, dialog };
}
