import { useCallback, useEffect, useState } from "react";
import { api } from "../lib/api";
import { useAuth } from "../lib/auth";
import type { CrewSession } from "../lib/projects";
import { fmtDate } from "../pages/admin/AdminFrame";
import { Modal } from "./Modal";

/** Crew and day-worker time on an order or a project: people who don't sign in, logged as a session of N. */
export function CrewSessions({ workOrderId, projectId, canAdd, onChange }: { workOrderId?: string; projectId?: string; canAdd: boolean; onChange?: () => void }) {
  const { state, can } = useAuth();
  const meId = state.status === "signedIn" ? state.me.id : "";
  const [rows, setRows] = useState<CrewSession[]>([]);
  const [adding, setAdding] = useState(false);
  const [error, setError] = useState("");
  const q = workOrderId ? `workOrderId=${workOrderId}` : `projectId=${projectId}`;
  const load = useCallback(() => api<CrewSession[]>(`/api/crew-sessions?${q}`).then(setRows).catch((e) => setError(e.message)), [q]);
  useEffect(() => { load(); }, [load]);
  const total = rows.reduce((a, r) => a + r.laborHours, 0);

  return (
    <>
      <div className="section-label">Crew and day-worker time <span className="count">{total.toFixed(2)} h</span>
        {canAdd && <button className="mini" onClick={() => setAdding(true)}>+ Add crew session</button>}</div>
      {error && <div className="error" onClick={() => setError("")}>{error}</div>}
      <table className="grid-table compact">
        <thead><tr><th>Started</th><th>Stopped</th><th className="num">Paused</th><th className="num">Crew</th><th>Lead</th><th className="num">Labor hours</th><th className="no-print" /></tr></thead>
        <tbody>
          {rows.length === 0 && <tr className="static"><td colSpan={7} className="muted">No crew sessions. Labor hours = (stop − start − paused) × crew size.</td></tr>}
          {rows.map((r) => (
            <tr key={r.id} className="static">
              <td>{fmtDate(r.startedAt)}</td><td>{fmtDate(r.endedAt)}</td><td className="num mono">{r.pausedMinutes} min</td><td className="num mono">{r.crewSize}</td>
              <td>{r.lead ?? "—"}{r.note && <small className="muted"> · {r.note}</small>}</td><td className="num mono">{r.laborHours.toFixed(2)}</td>
              <td className="no-print">{(r.createdById === meId || can("time.manage")) && <button className="mini ghost" onClick={async () => {
                if (!confirm("Delete this crew session?")) return;
                try { await api(`/api/crew-sessions/${r.id}`, { method: "DELETE" }); await load(); onChange?.(); } catch (e) { setError((e as Error).message); }
              }}>Delete</button>}</td>
            </tr>
          ))}
        </tbody>
      </table>
      {adding && <AddSession workOrderId={workOrderId} projectId={projectId} onClose={() => setAdding(false)} onSaved={async () => { setAdding(false); await load(); onChange?.(); }} />}
    </>
  );
}

function AddSession({ workOrderId, projectId, onClose, onSaved }: { workOrderId?: string; projectId?: string; onClose: () => void; onSaved: () => void }) {
  const [f, setF] = useState({ startedAt: "", endedAt: "", paused: "0", crew: "2", lead: "", note: "" });
  const [error, setError] = useState("");
  const mins = f.startedAt && f.endedAt ? (Date.parse(f.endedAt) - Date.parse(f.startedAt)) / 60000 - Number(f.paused || 0) : 0;
  const preview = mins > 0 ? (mins / 60) * Number(f.crew || 0) : 0;
  const save = async () => {
    try {
      await api("/api/crew-sessions", { method: "POST", body: {
        workOrderId: workOrderId ?? null, projectId: workOrderId ? null : projectId ?? null, startedAt: new Date(f.startedAt).toISOString(), endedAt: new Date(f.endedAt).toISOString(),
        pausedMinutes: Number(f.paused || 0), crewSize: Number(f.crew || 0), lead: f.lead.trim() || null, note: f.note.trim() || null } });
      onSaved();
    } catch (e) { setError((e as Error).message); }
  };
  return (
    <Modal title="Add crew session" onClose={onClose} actions={<button className="rb primary" disabled={!f.startedAt || !f.endedAt} onClick={save}>Save</button>}>
      {error && <div className="error">{error}</div>}
      <div className="fields two">
        <label>Started<input type="datetime-local" value={f.startedAt} onChange={(e) => setF({ ...f, startedAt: e.target.value })} /></label>
        <label>Stopped<input type="datetime-local" value={f.endedAt} onChange={(e) => setF({ ...f, endedAt: e.target.value })} /></label>
        <label>Paused (minutes) <small>never counted</small><input type="number" min="0" value={f.paused} onChange={(e) => setF({ ...f, paused: e.target.value })} /></label>
        <label>Crew size<input type="number" min="1" value={f.crew} onChange={(e) => setF({ ...f, crew: e.target.value })} /></label>
        <label className="span2">Lead or crew <small>optional</small><input value={f.lead} onChange={(e) => setF({ ...f, lead: e.target.value })} /></label>
        <label className="span2">Note <small>optional</small><input value={f.note} onChange={(e) => setF({ ...f, note: e.target.value })} /></label>
      </div>
      <p className="hint">Labor hours for this session: <b className="mono">{preview.toFixed(2)}</b></p>
    </Modal>
  );
}
