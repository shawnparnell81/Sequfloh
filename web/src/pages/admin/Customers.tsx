import { useCallback, useEffect, useState } from "react";
import { api } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import type { CustomerRec } from "../../lib/eng";
import { PrintButton } from "../../components/RecordBar";
import { Modal } from "../../components/Modal";
import { AdminFrame } from "./AdminFrame";

/** The customer and retailer list. Admin adds, renames, leaves out or removes them; parts and orders pick from it. */
export function Customers() {
  const { can } = useAuth();
  const manage = can("lines.manage");
  const [rows, setRows] = useState<CustomerRec[] | null>(null);
  const [error, setError] = useState("");
  const [edit, setEdit] = useState<{ id: string | null; name: string; isHidden: boolean } | null>(null);
  const [del, setDel] = useState<CustomerRec | null>(null);
  const load = useCallback(() => api<CustomerRec[]>("/api/eng/customers").then(setRows).catch((e) => setError(e.message)), []);
  useEffect(() => { load(); }, [load]);
  const act = async (fn: () => Promise<unknown>) => { try { await fn(); setError(""); await load(); } catch (e) { setError((e as Error).message); } };

  return (
    <AdminFrame title="Customers" actions={manage && <button className="btn primary" onClick={() => setEdit({ id: null, name: "", isHidden: false })}>+ Add customer</button>}>
      {error && <div className="error">{error}</div>}
      <div className="list-tools no-print"><span className="count">{rows?.length ?? 0} customers and retailers</span><PrintButton /></div>
      {rows && rows.length > 0 && (
        <table className="grid-table">
          <thead><tr><th>Customer or retailer</th><th className="num">Parts</th><th>In the pick lists</th>{manage && <th className="no-print" />}</tr></thead>
          <tbody>{rows.map((c) => (
            <tr key={c.id} className="static">
              <td className="strong">{c.name}</td><td className="num mono">{c.parts}</td>
              <td>{c.isHidden ? <span className="state off">Left out</span> : <span className="state ok">Shown</span>}</td>
              {manage && <td className="no-print row-acts">
                <button className="mini ghost" onClick={() => setEdit({ id: c.id, name: c.name, isHidden: c.isHidden })}>Edit</button>
                <button className="mini ghost" onClick={() => act(() => api(`/api/eng/customers/${c.id}`, { method: "PUT", body: { name: c.name, isHidden: !c.isHidden } }))}>{c.isHidden ? "Show" : "Leave out"}</button>
                <button className="mini ghost danger-text" onClick={() => setDel(c)}>Remove</button>
              </td>}
            </tr>))}</tbody>
        </table>
      )}
      {rows?.length === 0 && <div className="drop-empty"><b>No customers yet</b>{manage && <span>Add the customers and retailers parts and orders are made for.</span>}</div>}
      {edit && (
        <Modal title={edit.id ? "Edit customer" : "New customer"} onClose={() => setEdit(null)}
          actions={<button className="rb primary" disabled={!edit.name.trim()} onClick={() => act(async () => {
            const body = { name: edit.name, isHidden: edit.isHidden };
            if (edit.id) await api(`/api/eng/customers/${edit.id}`, { method: "PUT", body }); else await api("/api/eng/customers", { method: "POST", body });
            setEdit(null);
          })}>Save</button>}>
          <label>Name <small>saved exactly as typed</small><input value={edit.name} onChange={(e) => setEdit({ ...edit, name: e.target.value })} autoFocus /></label>
        </Modal>
      )}
      {del && (
        <Modal title={`Remove ${del.name} from the list?`} onClose={() => setDel(null)}
          actions={<button className="rb danger solid" onClick={() => act(async () => { await api(`/api/eng/customers/${del.id}`, { method: "DELETE" }); setDel(null); })}>Remove</button>}>
          <p>Parts and orders already saved with {del.name} keep it. It just won't be offered for new ones.</p>
        </Modal>
      )}
    </AdminFrame>
  );
}
