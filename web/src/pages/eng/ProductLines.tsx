import { useCallback, useEffect, useState } from "react";
import { api } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import type { Line } from "../../lib/eng";
import { PrintButton } from "../../components/RecordBar";
import { Modal } from "../../components/Modal";
import { EngFrame } from "./EngFrame";

/** Add, rename, drag to reorder, leave out or show product lines. */
export function ProductLines() {
  const { can } = useAuth();
  const manage = can("lines.manage");
  const [lines, setLines] = useState<Line[] | null>(null);
  const [error, setError] = useState("");
  const [edit, setEdit] = useState<{ id: string | null; name: string; description: string; numberCode: string } | null>(null);
  const [del, setDel] = useState<Line | null>(null);
  const [dragId, setDragId] = useState<string | null>(null);
  const load = useCallback(() => api<Line[]>("/api/eng/lines").then(setLines).catch((e) => setError(e.message)), []);
  useEffect(() => { load(); }, [load]);
  const act = async (fn: () => Promise<unknown>) => { try { await fn(); setError(""); await load(); } catch (e) { setError((e as Error).message); } };

  const dropOn = (target: string) => {
    if (!lines || !dragId || dragId === target) return;
    const ids = lines.map((l) => l.id).filter((x) => x !== dragId);
    ids.splice(ids.indexOf(target), 0, dragId);
    setLines(ids.map((x) => lines.find((l) => l.id === x)!));
    act(() => api("/api/eng/lines/order", { method: "PUT", body: { ids } }));
  };

  return (
    <EngFrame title="Product Lines" actions={manage && <button className="btn primary" onClick={() => setEdit({ id: null, name: "", description: "", numberCode: "" })}>+ Add product line</button>}>
      {error && <div className="error">{error}</div>}
      <div className="list-tools no-print"><span className="count">{lines?.length ?? 0} lines{manage && " · drag to reorder"}</span><PrintButton /></div>
      {lines && lines.length > 0 && (
        <table className="grid-table">
          <thead><tr>{manage && <th className="no-print" />}<th>Product line</th><th>Description</th><th>Work order number code</th><th className="num">Parts</th><th className="num">No drawing</th><th>On the rail</th>{manage && <th className="no-print" />}</tr></thead>
          <tbody>{lines.map((l) => (
            <tr key={l.id} className={`static ${dragId === l.id ? "dragging" : ""}`} draggable={manage}
              onDragStart={() => setDragId(l.id)} onDragEnd={() => setDragId(null)}
              onDragOver={(e) => manage && dragId && e.preventDefault()} onDrop={() => dropOn(l.id)}>
              {manage && <td className="no-print grab">⋮⋮</td>}
              <td className="strong">{l.name}</td><td>{l.description}</td><td className="mono">{l.numberCode}</td>
              <td className="num mono">{l.parts}</td><td className="num mono">{l.noDrawing}</td>
              <td>{l.isHidden ? <span className="state off">Left out</span> : <span className="state ok">Shown</span>}</td>
              {manage && <td className="no-print row-acts">
                <button className="mini ghost" onClick={() => setEdit({ id: l.id, name: l.name, description: l.description ?? "", numberCode: l.numberCode ?? "" })}>Edit</button>
                <button className="mini ghost" onClick={() => act(() => api(`/api/eng/lines/${l.id}`, { method: "PUT", body: { name: l.name, description: l.description, numberCode: l.numberCode, isHidden: !l.isHidden } }))}>{l.isHidden ? "Show" : "Leave out"}</button>
                <button className="mini ghost danger-text" onClick={() => setDel(l)}>Delete</button>
              </td>}
            </tr>))}</tbody>
        </table>
      )}
      {lines?.length === 0 && <div className="drop-empty"><b>No product lines yet</b>{manage && <span>Add your first product line to start the Part Master.</span>}</div>}
      {edit && (
        <Modal title={edit.id ? "Edit product line" : "New product line"} onClose={() => setEdit(null)}
          actions={<button className="rb primary" disabled={!edit.name.trim()} onClick={() => act(async () => {
            const existing = lines?.find((l) => l.id === edit.id);
            const body = { name: edit.name, description: edit.description, numberCode: edit.numberCode, isHidden: existing?.isHidden ?? false };
            if (edit.id) await api(`/api/eng/lines/${edit.id}`, { method: "PUT", body }); else await api("/api/eng/lines", { method: "POST", body });
            setEdit(null);
          })}>Save</button>}>
          <div className="fields">
            <label>Name<input value={edit.name} onChange={(e) => setEdit({ ...edit, name: e.target.value })} autoFocus /></label>
            <label>Description <small>optional</small><input value={edit.description} onChange={(e) => setEdit({ ...edit, description: e.target.value })} /></label>
            <label>Work order number code <small>optional</small><input className="mono" value={edit.numberCode} onChange={(e) => setEdit({ ...edit, numberCode: e.target.value })} /></label>
            <p className="muted">Used in automatic work order numbers, for example CSA in <span className="mono">WO-VAL-CSA26-001</span>. Leave blank if this line has no code; new orders then use <span className="mono">WO-VAL-26-001</span>. Up to 10 letters or digits. Nothing is filled in for you.</p>
          </div>
        </Modal>
      )}
      {del && (
        <Modal title={`Delete ${del.name}?`} onClose={() => setDel(null)}
          actions={<button className="rb danger solid" onClick={() => act(async () => { await api(`/api/eng/lines/${del.id}`, { method: "DELETE" }); setDel(null); })}>Delete</button>}>
          <p>{del.parts > 0 ? `This line has ${del.parts} parts. Move or delete them first.` : "This can't be undone."}</p>
        </Modal>
      )}
    </EngFrame>
  );
}
