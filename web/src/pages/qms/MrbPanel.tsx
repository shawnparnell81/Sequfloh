import { useCallback, useEffect, useState } from "react";
import { Link, useNavigate } from "react-router-dom";
import { api } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import { Modal } from "../../components/Modal";
import { FieldsForm, Pill, body } from "./kit";

type Mrb = { id: string; disposition: string; quantity: number; justification: string; customerApprovalRequired: boolean; customerApprovalReference: string | null; members: string | null; createdByName: string; erpReference: string | null };
type Data = { dispositions: Mrb[]; options: string[]; capas: { id: string; number: string; status: string }[]; scars: { id: string; number: string; status: string }[] };

/** MRB dispositions, close / reopen, and linked CAPAs and SCARs, shown on the NCR record. */
export function MrbPanel({ ncrId, status, quantity, onChanged }: { ncrId: string; status: string; quantity: number | null; onChanged: () => void }) {
  const { can } = useAuth();
  const navigate = useNavigate();
  const [d, setD] = useState<Data | null>(null);
  const [adding, setAdding] = useState<Record<string, unknown> | null>(null);
  const [error, setError] = useState("");
  const [nsEnabled, setNsEnabled] = useState(false);
  const manageNs = can("settings.manage") || can("roles.manage");
  const load = useCallback(() => api<Data>(`/api/ncr/${ncrId}/mrb`).then(setD).catch((e) => setError(e.message)), [ncrId]);
  useEffect(() => { if (manageNs) api<{ enabled: boolean }>("/api/netsuite/status").then((s) => setNsEnabled(s.enabled)).catch(() => setNsEnabled(false)); }, [manageNs]);
  useEffect(() => { load(); }, [load]);
  const act = async (fn: () => Promise<unknown>) => { try { await fn(); setError(""); await load(); onChanged(); } catch (e) { setError((e as Error).message); } };
  if (!d) return null;
  const closed = status === "Closed";
  const done = d.dispositions.reduce((n, x) => n + x.quantity, 0);
  return (
    <div className="qms-step">
      <h3>Material Review Board{quantity ? <small className="muted"> {done} of {quantity} pieces dispositioned</small> : null}
        {!closed && can("ncr.mrb") && <button className="mini no-print" onClick={() => setAdding({ disposition: "Scrap", quantity: Math.max(1, (quantity ?? 0) - done) || 1 })}>+ Disposition</button>}</h3>
      {error && <div className="error" onClick={() => setError("")}>{error}</div>}
      {d.dispositions.length === 0 ? <p className="muted">No MRB dispositions yet.</p> : (
        <table className="grid-table"><thead><tr><th>Disposition</th><th className="num">Qty</th><th>Justification</th><th>Customer approval</th><th>By</th><th className="no-print"></th></tr></thead>
          <tbody>{d.dispositions.map((m) => (
            <tr key={m.id} className="static">
              <td><b>{m.disposition}</b></td><td className="num">{m.quantity}</td><td className="pre">{m.justification}</td>
              <td>{!m.customerApprovalRequired ? "Not needed" : m.customerApprovalReference ? <span className="mono">{m.customerApprovalReference}</span> :
                can("ncr.mrb") && !closed ? <button className="mini" onClick={() => { const ref = prompt("Customer approval reference"); if (ref?.trim()) act(() => api(`/api/ncr/${ncrId}/mrb/${m.id}/approval`, { method: "POST", body: { reference: ref.trim() } })); }}>Record approval</button> : <b className="t-warn">Waiting</b>}</td>
              <td>{m.createdByName}</td>
              <td className="no-print">
                {m.erpReference ? <span className="muted" title="Sent to NetSuite">NetSuite {m.erpReference}</span>
                  : m.disposition === "Scrap" && manageNs && (nsEnabled
                    ? <button className="mini" onClick={() => act(() => api(`/api/ncr/${ncrId}/mrb/${m.id}/netsuite`, { method: "POST", body: {} }))}>Queue for NetSuite</button>
                    : <span className="muted">Turn on Enabled under Admin, NetSuite, before queueing.</span>)}
                {!closed && !m.erpReference && can("ncr.mrb") && <button className="mini ghost danger-text" onClick={() => confirm("Remove this disposition?") && act(() => api(`/api/ncr/${ncrId}/mrb/${m.id}`, { method: "DELETE" }))}>Remove</button>}</td>
            </tr>
          ))}</tbody></table>
      )}
      <div className="qms-moves no-print">
        {can("ncr.decide") && !closed && <button className="btn" onClick={() => act(() => api(`/api/ncr/${ncrId}/close`, { method: "POST", body: {} }))}>Close NCR</button>}
        {can("ncr.decide") && closed && <button className="btn" onClick={() => { const n = prompt("Why is the NCR reopened?"); if (n?.trim()) act(() => api(`/api/ncr/${ncrId}/reopen`, { method: "POST", body: { note: n.trim() } })); }}>Reopen NCR</button>}
        {can("capa.edit") && <button className="btn" onClick={() => act(async () => { const r = await api<{ id: string }>(`/api/ncr/${ncrId}/capa`, { method: "POST" }); navigate(`/m/capa/${r.id}`); })}>Open CAPA</button>}
        {d.capas.map((c) => <Link key={c.id} to={`/m/capa/${c.id}`} className="mini">{c.number} <Pill status={c.status} /></Link>)}
        {d.scars.map((c) => <Link key={c.id} to={`/m/scars/${c.id}`} className="mini">{c.number} <Pill status={c.status} /></Link>)}
      </div>
      {adding && (
        <Modal title="MRB disposition" onClose={() => setAdding(null)} actions={<button className="rb primary" onClick={() => act(async () => { await api(`/api/ncr/${ncrId}/mrb`, { method: "POST", body: body(adding) }); setAdding(null); })}>Save</button>}>
          <p className="muted">Use as is and Repair need the customer's approval before the NCR can close.</p>
          <FieldsForm value={adding} onChange={setAdding} fields={[
            { key: "disposition", label: "Disposition", kind: "select", options: d.options }, { key: "quantity", label: "Quantity", kind: "number" },
            { key: "members", label: "MRB members" }, { key: "customerApprovalReference", label: "Customer approval reference", hint: "if already given" },
            { key: "justification", label: "Justification", kind: "long" },
          ]} />
        </Modal>
      )}
    </div>
  );
}
