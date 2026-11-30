import { useCallback, useEffect, useState } from "react";
import { api } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import type { BrandRec } from "../../lib/eng";
import { PrintButton } from "../../components/RecordBar";
import { Modal } from "../../components/Modal";
import { AdminFrame } from "./AdminFrame";

/** The brand list. Admin adds, renames, leaves out or removes brands; parts pick from it. Nothing is on it until someone adds it. */
export function Brands() {
  const { can } = useAuth();
  const manage = can("lines.manage");
  const [rows, setRows] = useState<BrandRec[] | null>(null);
  const [error, setError] = useState("");
  const [edit, setEdit] = useState<{ id: string | null; name: string; isHidden: boolean } | null>(null);
  const [del, setDel] = useState<BrandRec | null>(null);
  const load = useCallback(() => api<BrandRec[]>("/api/eng/brands").then(setRows).catch((e) => setError(e.message)), []);
  useEffect(() => { load(); }, [load]);
  const act = async (fn: () => Promise<unknown>) => { try { await fn(); setError(""); await load(); } catch (e) { setError((e as Error).message); } };

  return (
    <AdminFrame title="Brands" actions={manage && <button className="btn primary" onClick={() => setEdit({ id: null, name: "", isHidden: false })}>+ Add brand</button>}>
      {error && <div className="error">{error}</div>}
      <div className="list-tools no-print"><span className="count">{rows?.length ?? 0} brands</span><PrintButton /></div>
      {rows && rows.length > 0 && (
        <table className="grid-table">
          <thead><tr><th>Brand</th><th className="num">Parts</th><th>In the pick lists</th>{manage && <th className="no-print" />}</tr></thead>
          <tbody>{rows.map((b) => (
            <tr key={b.id} className="static">
              <td className="strong">{b.name}</td><td className="num mono">{b.parts}</td>
              <td>{b.isHidden ? <span className="state off">Left out</span> : <span className="state ok">Shown</span>}</td>
              {manage && <td className="no-print row-acts">
                <button className="mini ghost" onClick={() => setEdit({ id: b.id, name: b.name, isHidden: b.isHidden })}>Edit</button>
                <button className="mini ghost" onClick={() => act(() => api(`/api/eng/brands/${b.id}`, { method: "PUT", body: { name: b.name, isHidden: !b.isHidden } }))}>{b.isHidden ? "Show" : "Leave out"}</button>
                <button className="mini ghost danger-text" onClick={() => setDel(b)}>Remove</button>
              </td>}
            </tr>))}</tbody>
        </table>
      )}
      {rows?.length === 0 && <div className="drop-empty"><b>No brands yet</b>{manage && <span>Add the brands parts are sold under.</span>}</div>}
      {edit && (
        <Modal title={edit.id ? "Edit brand" : "New brand"} onClose={() => setEdit(null)}
          actions={<button className="rb primary" disabled={!edit.name.trim()} onClick={() => act(async () => {
            const body = { name: edit.name, isHidden: edit.isHidden };
            if (edit.id) await api(`/api/eng/brands/${edit.id}`, { method: "PUT", body }); else await api("/api/eng/brands", { method: "POST", body });
            setEdit(null);
          })}>Save</button>}>
          <label>Name <small>saved exactly as typed</small><input value={edit.name} onChange={(e) => setEdit({ ...edit, name: e.target.value })} autoFocus /></label>
        </Modal>
      )}
      {del && (
        <Modal title={`Remove ${del.name} from the list?`} onClose={() => setDel(null)}
          actions={<button className="rb danger solid" onClick={() => act(async () => { await api(`/api/eng/brands/${del.id}`, { method: "DELETE" }); setDel(null); })}>Remove</button>}>
          <p>{del.parts > 0 ? `The ${del.parts} ${del.parts === 1 ? "part" : "parts"} under ${del.name} will no longer show it. The parts themselves stay.` : `No parts are under ${del.name}.`}</p>
        </Modal>
      )}
    </AdminFrame>
  );
}
