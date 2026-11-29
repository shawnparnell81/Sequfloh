import { useEffect, useState } from "react";
import { api } from "../../lib/api";
import { AdminFrame } from "./AdminFrame";

/** Admin: how long open tabs are kept for the next sign-in. Signing in itself always ends when the browser closes. */
export function SignInSettings() {
  const [minutes, setMinutes] = useState<number | null>(null);
  const [draft, setDraft] = useState("");
  const [msg, setMsg] = useState("");
  const [error, setError] = useState("");
  useEffect(() => { api<{ tabRestoreMinutes: number }>("/api/admin/signin-settings").then((r) => { setMinutes(r.tabRestoreMinutes); setDraft(String(r.tabRestoreMinutes)); }).catch((e) => setError(e.message)); }, []);
  const save = async () => {
    try { const r = await api<{ tabRestoreMinutes: number }>("/api/admin/signin-settings", { method: "PUT", body: { tabRestoreMinutes: Number(draft) } }); setMinutes(r.tabRestoreMinutes); setMsg("Saved."); setError(""); }
    catch (e) { setError((e as Error).message); setMsg(""); }
  };
  return (
    <AdminFrame title="Sign-in">
      {error && <div className="error">{error}</div>}
      <div className="setting-row">
        <div><b>Bring open tabs back for</b>
          <small>When someone signs in again within this many minutes of leaving, their open tabs come back where they left off. After that, all their tabs are cleared. 0 means tabs never come back. Default 30.</small></div>
        <input type="number" min={0} max={1440} className="mono num-input" value={draft} onChange={(e) => setDraft(e.target.value)} /> <span>minutes</span>
        <button className="btn primary" disabled={draft === String(minutes) || draft === ""} onClick={save}>Save</button>
        {msg && <span className="save-note">{msg}</span>}
      </div>
      <div className="setting-row">
        <div><b>Staying signed in</b>
          <small>Closing the browser always signs people out, and they sign in again next time. "Remember me" on the sign-in page only remembers their email in that browser. This isn't a setting.</small></div>
      </div>
    </AdminFrame>
  );
}
