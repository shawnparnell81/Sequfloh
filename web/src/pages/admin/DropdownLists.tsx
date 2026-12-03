import { useEffect, useState } from "react";
import { api } from "../../lib/api";
import { forgetDropdowns } from "../../lib/dropdowns";
import { AdminFrame } from "./AdminFrame";

type Val = { id?: string; label: string; isActive: boolean; isDefault: boolean };
type List = { id: string; key: string; name: string; description: string | null; builtIn: boolean; values: Val[] };

/** Admin · Dropdown lists: the pick-lists Sequfloh kept, editable. Turn a value off instead of deleting it; built-in lists can't be deleted. */
export function DropdownLists() {
  const [lists, setLists] = useState<List[] | null>(null);
  const [sel, setSel] = useState<string | null>(null);
  const [draft, setDraft] = useState<List | null>(null);
  const [newName, setNewName] = useState("");
  const [msg, setMsg] = useState("");
  const [error, setError] = useState("");
  const load = () => api<List[]>("/api/admin/dropdowns").then(setLists).catch((e) => setError(e.message));
  useEffect(() => { load(); }, []);
  const open = (l: List) => { setSel(l.id); setDraft(structuredClone(l)); setMsg(""); setError(""); };
  const setVal = (i: number, p: Partial<Val>) => setDraft((d) => d && { ...d, values: d.values.map((v, j) => j === i ? { ...v, ...p } : p.isDefault ? { ...v, isDefault: false } : v) });
  const move = (i: number, by: number) => setDraft((d) => { if (!d) return d; const v = [...d.values]; const j = i + by; if (j < 0 || j >= v.length) return d; [v[i], v[j]] = [v[j], v[i]]; return { ...d, values: v }; });
  const run = async (f: () => Promise<void>) => { setError(""); setMsg(""); try { await f(); } catch (e) { setError((e as Error).message); } };
  const save = () => draft && run(async () => {
    const r = await api<List>(`/api/admin/dropdowns/${draft.id}`, { method: "PUT", body: { name: draft.name, description: draft.description, values: draft.values } });
    forgetDropdowns(); await load(); setDraft(structuredClone(r)); setMsg("Saved.");
  });
  const add = () => run(async () => {
    const r = await api<List>("/api/admin/dropdowns", { method: "POST", body: { name: newName, description: null, values: [] } });
    forgetDropdowns(); setNewName(""); await load(); open(r);
  });
  const remove = () => draft && confirm(`Delete the list "${draft.name}"?`) && run(async () => {
    await api(`/api/admin/dropdowns/${draft.id}`, { method: "DELETE" }); forgetDropdowns(); setSel(null); setDraft(null); await load();
  });
  return (
    <AdminFrame title="Dropdown lists" actions={draft && <button className="btn primary" onClick={save}>Save list</button>}>
      {error && <div className="error" onClick={() => setError("")}>{error}</div>}
      <div className="dd-layout">
        <aside className="dd-side">
          {lists?.map((l) => <button key={l.id} className={`dd-item${sel === l.id ? " on" : ""}`} onClick={() => open(l)}>{l.name}{!l.builtIn && <small> · custom</small>}</button>)}
          <div className="dd-new"><input placeholder="New list name" value={newName} maxLength={120} onChange={(e) => setNewName(e.target.value)} /><button className="btn" disabled={!newName.trim()} onClick={add}>Add list</button></div>
        </aside>
        <div className="dd-main">
          {!draft && <div className="drop-empty"><b>Pick a list</b><span>Choose a list on the left to edit its values.</span></div>}
          {draft && <>
            <div className="fields two">
              <label>List name<input value={draft.name} maxLength={120} onChange={(e) => setDraft({ ...draft, name: e.target.value })} /></label>
              <label>Description<input value={draft.description ?? ""} maxLength={500} onChange={(e) => setDraft({ ...draft, description: e.target.value })} /></label>
            </div>
            <table className="grid-table">
              <thead><tr><th>Value</th><th>On</th><th>Default</th><th /></tr></thead>
              <tbody>{draft.values.map((v, i) => (
                <tr key={v.id ?? i}>
                  <td><input value={v.label} maxLength={200} onChange={(e) => setVal(i, { label: e.target.value })} /></td>
                  <td><input type="checkbox" checked={v.isActive} onChange={(e) => setVal(i, { isActive: e.target.checked })} aria-label="On" /></td>
                  <td><input type="radio" name="dd-default" checked={v.isDefault} onChange={() => setVal(i, { isDefault: true })} aria-label="Default" /></td>
                  <td className="dd-row-actions"><button className="btn ghost" onClick={() => move(i, -1)}>↑</button><button className="btn ghost" onClick={() => move(i, 1)}>↓</button>
                    <button className="btn ghost" onClick={() => setDraft({ ...draft, values: draft.values.filter((_, j) => j !== i) })}>Remove</button></td>
                </tr>))}</tbody>
            </table>
            <div className="dd-actions"><button className="btn" onClick={() => setDraft({ ...draft, values: [...draft.values, { label: "", isActive: true, isDefault: false }] })}>Add value</button>
              {!draft.builtIn && <button className="btn ghost" onClick={remove}>Delete list</button>}
              {msg && <span className="save-note">{msg}</span>}</div>
            <p className="muted small">Removing a value here doesn't change records that already use it. Turn it off to stop offering it.</p>
          </>}
        </div>
      </div>
    </AdminFrame>
  );
}
