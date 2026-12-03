import { useCallback, useEffect, useState } from "react";
import { PrioritiesEditor } from "../../lib/floor";
import { Link } from "react-router-dom";
import { api } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import { KIND_LABEL, TYPE_COLORS, type WoType } from "../../lib/wo";
import { PrintButton } from "../../components/RecordBar";
import { Modal } from "../../components/Modal";
import { AdminFrame } from "./AdminFrame";

type Edit = { id: string | null; name: string; prefix: string; kind: string; color: string; isActive: boolean; nextNumber: number; orders: number };
const empty: Edit = { id: null, name: "", prefix: "", kind: "standard", color: "orange", isActive: true, nextNumber: 1, orders: 0 };
// The types the plan lists. Admin types each prefix; nothing is made up.
const PLAN_TYPES = [["Repair", "repair"], ["Rework", "standard"], ["Validation", "standard"], ["Development", "standard"], ["FAI", "fai"], ["Inspection request", "standard"]] as const;

/** Admin: work order types (name, prefix, next number, kind, color, on/off), and their order. */
const year = new Date().getFullYear();
const yy = String(year).slice(-2);

export function WoTypes() {
  const { can } = useAuth();
  const manage = can("wo.types");
  const [types, setTypes] = useState<WoType[] | null>(null);
  const [edit, setEdit] = useState<Edit | null>(null);
  const [plan, setPlan] = useState(false);
  const [dragId, setDragId] = useState<string | null>(null);
  const [error, setError] = useState("");
  const load = useCallback(async () => {
    try { setTypes(await api<WoType[]>("/api/wo-types")); } catch (e) { setError((e as Error).message); }
  }, []);
  useEffect(() => { load(); }, [load]);
  const act = async (fn: () => Promise<unknown>) => { try { await fn(); setError(""); await load(); return true; } catch (e) { setError((e as Error).message); return false; } };

  const dropOn = (target: string) => {
    if (!types || !dragId || dragId === target) return;
    const ids = types.map((t) => t.id).filter((x) => x !== dragId);
    ids.splice(ids.indexOf(target), 0, dragId);
    setTypes(ids.map((x) => types.find((t) => t.id === x)!));
    act(() => api("/api/wo-types/order", { method: "PUT", body: ids }));
  };

  return (
    <AdminFrame title="Order Types" actions={manage && <button className="btn primary" onClick={() => setEdit({ ...empty })}>+ Add type</button>}>
      {error && <div className="error" onClick={() => setError("")}>{error}</div>}
      <div className="list-tools no-print"><span className="count">{types?.length ?? 0} types{manage && " · drag to reorder"}</span>
        {manage && types?.length === 0 && <button className="btn" onClick={() => setPlan(true)}>Start with the plan's types…</button>}<PrintButton /></div>
      {types && types.length === 0 && <div className="empty-board">No work order types yet. Orders can't be created until at least one exists.</div>}
      {types && types.length > 0 && (
        <table className="grid-table">
          <thead><tr>{manage && <th className="no-print" />}<th>Type</th><th>Prefix</th><th>Numbered</th><th>Brings</th><th className="num">Orders</th><th>Status</th>{manage && <th className="no-print" />}</tr></thead>
          <tbody>{types.map((t) => (
            <tr key={t.id} className={`static ${dragId === t.id ? "dragging" : ""}`} draggable={manage}
              onDragStart={() => setDragId(t.id)} onDragEnd={() => setDragId(null)} onDragOver={(e) => manage && dragId && e.preventDefault()} onDrop={() => dropOn(t.id)}>
              {manage && <td className="grip no-print">⋮⋮</td>}
              <td><span className={`typetag c-${t.color}`}>{t.name}</span></td>
              <td className="mono b">{t.prefix}</td>
              <td className="mono">WO-{t.prefix}-<i>line code</i>{yy}-001</td>
              <td>{KIND_LABEL[t.kind]}</td>
              <td className="num mono">{t.orders}</td>
              <td><span className={`state ${t.isActive ? "ok" : "off"}`}>{t.isActive ? "On" : "Off"}</span></td>
              {manage && <td className="nowrap no-print">
                <button className="mini" onClick={() => setEdit({ ...t })}>Edit</button>{" "}
                <button className="mini" onClick={() => act(() => api(`/api/wo-types/${t.id}`, { method: "PUT", body: { ...t, isActive: !t.isActive } }))}>{t.isActive ? "Turn off" : "Turn on"}</button>{" "}
                <button className="mini ghost" disabled={t.orders > 0} title={t.orders > 0 ? "Has orders: turn it off instead" : undefined} onClick={() => { if (confirm(`Delete the ${t.name} type?`)) act(() => api(`/api/wo-types/${t.id}`, { method: "DELETE" })); }}>Delete</button>
              </td>}
            </tr>))}</tbody>
        </table>
      )}

      <div className="setting-row">
        <div><b>Validation forms</b>
          <small>FAI orders pick their validation form from the Forms library. Forms assigned to the part's product line are listed first; nothing is picked automatically.</small></div>
        <Link className="btn" to="/forms/assign">Product-line assignments</Link>
      </div>

      {edit && (
        <Modal title={edit.id ? `Edit ${edit.name}` : "Add work order type"} onClose={() => setEdit(null)}
          actions={<button className="rb primary" disabled={!edit.name.trim() || !edit.prefix.trim()} onClick={async () => {
            const body = { name: edit.name, prefix: edit.prefix, kind: edit.kind, color: edit.color, isActive: edit.isActive, nextNumber: edit.nextNumber };
            if (await act(() => edit.id ? api(`/api/wo-types/${edit.id}`, { method: "PUT", body }) : api("/api/wo-types", { method: "POST", body }))) setEdit(null);
          }}>Save</button>}>
          <div className="fields two">
            <label>Name<input value={edit.name} onChange={(e) => setEdit({ ...edit, name: e.target.value })} autoFocus /></label>
            <label>Prefix <small>goes in front of the number</small><input className="mono" value={edit.prefix} onChange={(e) => setEdit({ ...edit, prefix: e.target.value })} /></label>
            <div className="field"><span className="flabel">Order numbers</span><small className="hint">As in Sequfloh: <b className="mono">WO-{edit.prefix || "…"}-<i>line code</i>{yy}-001</b>, then 002. The line code is the work order number code on the part&apos;s product line (Engineering → Product lines). If the line has no code, or the order has no part, the number is <b className="mono">WO-{edit.prefix || "…"}-{yy}-001</b>. Existing order numbers are not changed.</small></div>
            <label>Brings<select value={edit.kind} disabled={edit.orders > 0} onChange={(e) => setEdit({ ...edit, kind: e.target.value })}>{Object.entries(KIND_LABEL).map(([k, l]) => <option key={k} value={k}>{l}</option>)}</select></label>
            <div className="field span2"><span className="flabel">Color on the board</span>
              <div className="swatches">{TYPE_COLORS.map((c) => <button type="button" key={c} className={`sw c-${c}${edit.color === c ? " on" : ""}`} onClick={() => setEdit({ ...edit, color: c })} aria-label={c} />)}</div></div>
            <label className="switch-row span2"><input type="checkbox" checked={edit.isActive} onChange={(e) => setEdit({ ...edit, isActive: e.target.checked })} /><span className="switch" aria-hidden /><span><b>Turned on</b><small>Only types that are on can be picked for new orders.</small></span></label>
          </div>
        </Modal>
      )}
      {plan && <PlanTypes onClose={() => setPlan(false)} onDone={() => { setPlan(false); load(); }} />}
      <PrioritiesEditor canEdit={manage} />
    </AdminFrame>
  );
}

function PlanTypes({ onClose, onDone }: { onClose: () => void; onDone: () => void }) {
  const [rows, setRows] = useState<{ name: string; kind: string; prefix: string; on: boolean }[]>(PLAN_TYPES.map(([name, kind]) => ({ name, kind, prefix: "", on: true })));
  const [error, setError] = useState("");
  const ready = rows.filter((r) => r.on).every((r) => r.prefix.trim()) && rows.some((r) => r.on);
  return (
    <Modal wide title="Start with the plan's types" onClose={onClose} actions={<button className="rb primary" disabled={!ready} onClick={async () => {
      try {
        for (const [i, r] of rows.entries()) if (r.on) await api("/api/wo-types", { method: "POST", body: { name: r.name, prefix: r.prefix.trim(), kind: r.kind, color: TYPE_COLORS[i % TYPE_COLORS.length], isActive: true, nextNumber: 1 } });
        onDone();
      } catch (e) { setError((e as Error).message); }
    }}>Add these types</button>}>
      {error && <div className="error">{error}</div>}
      <p className="muted">Type the prefix your shop uses for each. Untick any you don't want. You can change names, numbers and colors after.</p>
      <table className="grid-table compact"><thead><tr><th /><th>Name</th><th>Brings</th><th>Prefix</th></tr></thead>
        <tbody>{rows.map((r, i) => (
          <tr key={i} className="static">
            <td><input type="checkbox" checked={r.on} onChange={(e) => setRows(rows.map((x, j) => j === i ? { ...x, on: e.target.checked } : x))} /></td>
            <td><input value={r.name} onChange={(e) => setRows(rows.map((x, j) => j === i ? { ...x, name: e.target.value } : x))} /></td>
            <td className="small">{KIND_LABEL[r.kind]}</td>
            <td><input className="mono" value={r.prefix} placeholder="required" onChange={(e) => setRows(rows.map((x, j) => j === i ? { ...x, prefix: e.target.value } : x))} /></td>
          </tr>))}</tbody></table>
    </Modal>
  );
}

