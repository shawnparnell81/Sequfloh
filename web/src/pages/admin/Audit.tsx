import { useEffect, useState } from "react";
import { api, type AuditRec } from "../../lib/api";
import { PrintButton } from "../../components/RecordBar";
import { AdminFrame, fmtDate } from "./AdminFrame";

/** Admin only. Off until an Admin turns it on; records real changes, not clicks or page views. */
export function Audit() {
  const [enabled, setEnabled] = useState<boolean | null>(null);
  const [rows, setRows] = useState<AuditRec[]>([]);
  const [error, setError] = useState("");

  const load = async () => {
    const s = await api<{ enabled: boolean }>("/api/admin/audit/settings");
    setEnabled(s.enabled);
    setRows(await api<AuditRec[]>("/api/admin/audit"));
  };
  useEffect(() => { load().catch((e) => setError(e.message)); }, []);

  const flip = async () => {
    setError("");
    try {
      await api("/api/admin/audit/settings", { method: "PUT", body: { enabled: !enabled } });
      await load();
    } catch (e) {
      setError((e as Error).message);
    }
  };

  return (
    <AdminFrame title="Audit trail">
      {error && <div className="error">{error}</div>}
      {enabled !== null && (
        <div className={`switch-card ${enabled ? "on" : ""}`}>
          <div>
            <div className="switch-state">Audit trail is {enabled ? "ON" : "OFF"}</div>
            <p>When it's on, TORQ'D records changes such as adding, editing and deleting records. It never records clicks or page views.</p>
          </div>
          <button className={`toggle ${enabled ? "on" : ""}`} role="switch" aria-checked={enabled} onClick={flip}><span /></button>
        </div>
      )}
      {rows.length > 0 && (
        <>
          <div className="list-tools"><span className="count">{rows.length} entries</span><PrintButton /></div>
          <table className="grid-table">
            <thead><tr><th>When</th><th>Who</th><th>Action</th><th>What</th></tr></thead>
            <tbody>
              {rows.map((a) => (
                <tr key={a.id} className="static">
                  <td className="mono nowrap">{fmtDate(a.at)}</td>
                  <td>{a.userName}</td>
                  <td><span className={`act a-${a.action}`}>{a.action}</span></td>
                  <td>{a.summary}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </>
      )}
    </AdminFrame>
  );
}
