import { useCallback, useState } from "react";
import { api } from "../../lib/api";
import { Thread } from "../messages/Messages";

/** The chat on one work order. Opening it joins you; @mention someone to bring them in. */
export function WoChat({ workOrderId }: { workOrderId: string }) {
  const [id, setId] = useState<string | null>(null);
  const [error, setError] = useState("");
  const changed = useCallback(() => undefined, []);
  const gone = useCallback(() => setId(null), []);
  const open = async () => {
    try { setId((await api<{ id: string }>(`/api/messages/wo/${workOrderId}`, { method: "POST" })).id); setError(""); }
    catch (e) { setError((e as Error).message); }
  };
  return (
    <div className="wo-chat no-print">
      <div className="section-label">Chat about this order</div>
      {error && <div className="error" onClick={() => setError("")}>{error}</div>}
      {id ? <div className="wo-chat-box"><Thread id={id} embedded onChanged={changed} onGone={gone} /></div>
        : <div className="wo-chat-closed"><button className="btn" onClick={open}>💬 Open the chat</button><span className="muted">Talk about this order with the people working it. Opening it adds it to your Messages; @mention someone to bring them in.</span></div>}
    </div>
  );
}
