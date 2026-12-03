import { useEffect, useState } from "react";
import { api } from "../../lib/api";
import { forgetImportsOn } from "../../lib/imports";
import { AdminFrame } from "./AdminFrame";

/** Admin: one switch for every Import button (on by default). Off hides the buttons and the server refuses imports. */
export function ImportsSettings() {
  const [on, setOn] = useState<boolean | null>(null);
  const [msg, setMsg] = useState("");
  const [error, setError] = useState("");
  useEffect(() => { api<{ enabled: boolean }>("/api/admin/imports").then((r) => setOn(r.enabled)).catch((e) => setError(e.message)); }, []);
  const save = async (enabled: boolean) => {
    try { const r = await api<{ enabled: boolean }>("/api/admin/imports", { method: "PUT", body: { enabled } }); setOn(r.enabled); forgetImportsOn(); setMsg(r.enabled ? "Imports are on." : "Imports are off."); setError(""); }
    catch (e) { setError((e as Error).message); setMsg(""); }
  };
  return (
    <AdminFrame title="Imports">
      {error && <div className="error">{error}</div>}
      {on !== null && <div className="setting-row">
        <div><b>Allow imports</b>
          <small>Shows the Import file and Import folder buttons on Work instructions, Procedures, Filled forms and inspection requests, and the other Import buttons (Part Master, assemblies, Drawings, File Room zip, form packages). Off hides every Import button and refuses imports. Nothing already imported changes. On by default.</small></div>
        <label className="check"><input type="checkbox" checked={on} onChange={(e) => save(e.target.checked)} aria-label="Allow imports" /></label>
        {msg && <span className="save-note">{msg}</span>}
      </div>}
    </AdminFrame>
  );
}
