import { useCallback, useEffect, useState } from "react";
import { api } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import { AdminFrame } from "./AdminFrame";

type Site = { id: string; name: string; isMain: boolean };

/** Site names Shawn types. The list starts empty. A site does not limit access. */
export function Sites() {
  const { can } = useAuth();
  const edit = can("settings.manage") || can("users.manage");
  const [rows, setRows] = useState<Site[] | null>(null);
  const [name, setName] = useState("");
  const [main, setMain] = useState(false);
  const [error, setError] = useState("");
  const load = useCallback(() => api<Site[]>("/api/sites").then(setRows).catch((e) => setError(e.message)), []);
  useEffect(() => { load(); }, [load]);
  const act = async (fn: () => Promise<unknown>) => { try { await fn(); setError(""); await load(); } catch (e) { setError((e as Error).message); } };
  return (
    <AdminFrame title="Sites">
      {error && <div className="error" onClick={() => setError("")}>{error}</div>}
      <p className="muted">Add the site names yourself. Assigning a site to a person does not change what they can open. Nothing else is tagged with a site.</p>
      {rows && rows.length === 0 && <div className="empty-board">No sites yet.</div>}
      {rows && rows.length > 0 && (
        <table className="grid-table">
          <thead><tr><th>Name</th><th>Main site</th><th /></tr></thead>
          <tbody>{rows.map((s) => (
            <tr key={s.id} className="static">
              <td className="strong">{s.name}</td>
              <td>{edit ? <label className="check"><input type="checkbox" checked={s.isMain} onChange={(e) => act(() => api(`/api/sites/${s.id}`, { method: "PUT", body: { name: s.name, isMain: e.target.checked } }))} /> Main</label> : s.isMain ? "Yes" : "No"}</td>
              <td>{edit && <button className="mini ghost" onClick={() => act(() => api(`/api/sites/${s.id}`, { method: "DELETE" }))}>Delete</button>}</td>
            </tr>
          ))}</tbody>
        </table>
      )}
      {edit && (
        <div className="fields" style={{ marginTop: 16 }}>
          <label>Name<input value={name} onChange={(e) => setName(e.target.value)} /></label>
          <label className="check"><input type="checkbox" checked={main} onChange={(e) => setMain(e.target.checked)} /> Main site</label>
          <button className="btn primary" disabled={!name.trim()} onClick={() => act(async () => { await api("/api/sites", { method: "POST", body: { name: name.trim(), isMain: main } }); setName(""); setMain(false); })}>Add site</button>
        </div>
      )}
    </AdminFrame>
  );
}
