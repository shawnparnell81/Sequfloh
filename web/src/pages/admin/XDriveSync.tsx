import { useEffect, useState } from "react";
import { api } from "../../lib/api";
import { AdminFrame, fmtDate } from "./AdminFrame";

type Run = { id: string; kind: string; computer: string | null; startedAt: string; lastAt: string; endedAt: string | null; scanned: number; added: number; updated: number; unchanged: number; skipped: number; errors: number; notes: string | null };
type Flag = { target: string; path: string; outcome: string; message: string | null; at: string };
type Data = { enabled: boolean; hasKey: boolean; keyMadeAt: string | null; keyMadeBy: string | null; runs: Run[]; flagged: Flag[]; synced: number };

const outcomeLabel: Record<string, string> = { conflict: "Changed in both", locked: "Locked form", review: "Needs a look", error: "Error" };

/** Admin · X: Drive sync: the on/off tick box, the sync key (shown once) and the sync log. */
export function XDriveSync() {
  const [data, setData] = useState<Data | null>(null);
  const [key, setKey] = useState("");
  const [msg, setMsg] = useState("");
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  const load = () => api<Data>("/api/admin/xdrive").then(setData).catch((e) => setError(e.message));
  useEffect(() => { load(); }, []);
  const act = async (fn: () => Promise<void>) => {
    setBusy(true); setError(""); setMsg("");
    try { await fn(); await load(); } catch (e) { setError((e as Error).message); } finally { setBusy(false); }
  };
  const toggle = (enabled: boolean) => act(async () => { await api("/api/admin/xdrive", { method: "PUT", body: { enabled } }); setMsg(enabled ? "X: Drive sync is on." : "X: Drive sync is off."); });
  const makeKey = () => {
    if (data?.hasKey && !window.confirm("Make a new key? The old key stops working right away, so the sync program needs the new one.")) return;
    act(async () => { const r = await api<{ key: string }>("/api/admin/xdrive/key", { method: "POST" }); setKey(r.key); });
  };
  const revoke = () => {
    if (!window.confirm("Revoke the sync key? The sync program stops working until you make a new key.")) return;
    act(async () => { await api("/api/admin/xdrive/key", { method: "DELETE" }); setKey(""); setMsg("The key is revoked."); });
  };
  const copy = async () => { try { await navigator.clipboard.writeText(key); setMsg("Key copied."); } catch { setMsg("Select the key and copy it."); } };
  const last = data?.runs[0];
  return (
    <AdminFrame title="X: Drive sync">
      {error && <div className="error" onClick={() => setError("")}>{error}</div>}
      {data && <>
        <p className="muted">Copies new and changed files from the X: drive into the matching folders, one way only. Pictures, CAD files, backup and batch files, packed archives, videos, and program files are left out. The CTW Automation folder, the Suspension Calculator folder, and the 3D Scans drawing folder are left out. Only a new PDF drawing is added. A changed drawing is left for a person, and LST-EQP-001 is not updated from the X: drive. A new folder is created only when a copied file is in it or under it. Nothing in the app is deleted, names are never changed, and locked Validation and Development forms are never changed. A file changed in the app since the last sync is listed below instead of being overwritten. Every change shows in the change history as "X: Drive sync".</p>
        <div className="setting-row">
          <div><b>Turn on X: Drive sync</b><small>Ticked lets the sync program send files. Empty refuses everything it sends.</small></div>
          <label className="check"><input type="checkbox" checked={data.enabled} disabled={busy} onChange={(e) => toggle(e.target.checked)} aria-label="Turn on X: Drive sync" /></label>
        </div>
        <div className="setting-row">
          <div><b>Sync key</b>
            <small>{data.hasKey ? `A key was made${data.keyMadeAt ? ` on ${fmtDate(data.keyMadeAt)}` : ""}${data.keyMadeBy ? ` by ${data.keyMadeBy}` : ""}. It is shown only once, when it's made.` : "No key yet. Make one and paste it into the sync program's config file."}</small></div>
          <span>
            <button className="btn" disabled={busy} onClick={makeKey}>{data.hasKey ? "Make a new key" : "Make a key"}</button>{" "}
            {data.hasKey && <button className="btn" disabled={busy} onClick={revoke}>Revoke key</button>}
          </span>
        </div>
        {key && <div className="setting-row">
          <div><b>Your new key</b><small>Copy it now and paste it into the config file. It won't be shown again.</small></div>
          <span><input className="company-name mono" readOnly value={key} onFocus={(e) => e.target.select()} aria-label="New sync key" /> <button className="btn" onClick={copy}>Copy</button></span>
        </div>}
        {msg && <span className="save-note">{msg}</span>}

        <div className="section-label">Sync log</div>
        <p className="muted">{last ? `Last run ${fmtDate(last.lastAt)}${last.computer ? ` on ${last.computer}` : ""}. ` : "The sync program hasn't run yet. "}{data.synced} X: drive files are matched to the app.</p>
        {data.runs.length > 0 && <table className="grid-table">
          <thead><tr><th>When</th><th>Kind</th><th>Checked</th><th>Added</th><th>Updated</th><th>Unchanged</th><th>Skipped</th><th>Errors</th></tr></thead>
          <tbody>
            {data.runs.map((r) => (
              <tr key={r.id} className="static" title={r.notes ?? ""}>
                <td className="mono nowrap">{fmtDate(r.lastAt)}</td>
                <td>{r.kind === "watch" ? "Saved file" : "Full scan"}</td>
                <td>{r.scanned}</td><td>{r.added}</td><td>{r.updated}</td><td>{r.unchanged}</td><td>{r.skipped}</td><td>{r.errors}</td>
              </tr>
            ))}
          </tbody>
        </table>}

        <div className="section-label">Needs a look</div>
        {data.flagged.length === 0 ? <p className="muted">Nothing needs a look.</p> : <table className="grid-table">
          <thead><tr><th>When</th><th>Where</th><th>X: drive path</th><th>What happened</th><th>Why</th></tr></thead>
          <tbody>
            {data.flagged.map((f) => (
              <tr key={f.target + f.path} className="static">
                <td className="mono nowrap">{fmtDate(f.at)}</td>
                <td>{f.target === "drawings" ? "Drawings" : f.target === "wi" ? "Work instructions" : "Files"}</td>
                <td>{f.path}</td>
                <td>{outcomeLabel[f.outcome] ?? f.outcome}</td>
                <td>{f.message}</td>
              </tr>
            ))}
          </tbody>
        </table>}
      </>}
    </AdminFrame>
  );
}
