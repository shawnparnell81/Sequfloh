import { useCallback, useEffect, useState } from "react";
import { api } from "../lib/api";
import { fmtDateTime } from "../lib/dates";
import { Modal } from "./Modal";

type ShareRow = { id: string; expiresAt: string; signedInOnly: boolean; note: string | null; createdAt: string; createdByName: string | null; status: string; opens: number; lastOpenedAt: string | null; revokedByName: string | null };

/** A link people can copy. Shown once; TORQ'D keeps only a fingerprint of it. */
export function CopyLink({ link, label = "Link" }: { link: string; label?: string }) {
  const [copied, setCopied] = useState(false);
  return (
    <div className="copy-link">
      <label>{label}<input readOnly value={link} onFocus={(e) => e.target.select()} /></label>
      <button className="btn primary" onClick={async () => { try { await navigator.clipboard.writeText(link); setCopied(true); } catch { setCopied(false); } }}>{copied ? "Copied" : "Copy link"}</button>
    </div>
  );
}

/** Share one file or one report with an expiring link, and see or turn off the links already made. */
export function ShareDialog({ kind, targetId, name, onClose }: { kind: "file" | "report"; targetId: string; name: string; onClose: () => void }) {
  const [rows, setRows] = useState<ShareRow[]>([]);
  const [days, setDays] = useState("7");
  const [signedInOnly, setSignedInOnly] = useState(true);
  const [note, setNote] = useState("");
  const [link, setLink] = useState("");
  const [error, setError] = useState("");
  const load = useCallback(() => api<ShareRow[]>(`/api/shares?kind=${kind}&targetId=${targetId}`).then(setRows).catch((e) => setError(e.message)), [kind, targetId]);
  useEffect(() => { load(); }, [load]);
  const make = async () => {
    try {
      const r = await api<{ link: string }>("/api/shares", { method: "POST", body: { kind, targetId, days: Number(days), signedInOnly, note: note || null } });
      setLink(r.link); setError(""); await load();
    } catch (e) { setError((e as Error).message); }
  };
  const off = async (id: string) => { try { await api(`/api/shares/${id}`, { method: "DELETE" }); await load(); } catch (e) { setError((e as Error).message); } };
  return (
    <Modal title={`Share ${name}`} onClose={onClose} wide actions={!link && <button className="rb primary" onClick={make}>Make link</button>}>
      {error && <div className="error">{error}</div>}
      {link ? (
        <>
          <CopyLink link={link} />
          <p className="hint">Copy it now: for safety it isn't shown again. Anyone you send it to {signedInOnly ? "must sign in to TORQ'D to open it" : "can open it without a TORQ'D account"}, until {fmtDateTime(rows[0]?.expiresAt ?? new Date())}. It opens only this {kind}.</p>
        </>
      ) : (
        <div className="fields two">
          <label>Link works for<select value={days} onChange={(e) => setDays(e.target.value)}>{[1, 3, 7, 14, 30].map((d) => <option key={d} value={d}>{d} day{d > 1 ? "s" : ""}</option>)}</select></label>
          <label className="inline-check share-who"><input type="checkbox" checked={signedInOnly} onChange={(e) => setSignedInOnly(e.target.checked)} /> Only people signed in to TORQ'D</label>
          <label className="span2">Note <small>optional, shown with the link</small><input value={note} maxLength={300} onChange={(e) => setNote(e.target.value)} /></label>
          <p className="hint span2">{kind === "file" ? "The link downloads the current version under its exact name." : "The link shows the report as it reads now, with Print, Excel and CSV. Nothing can be changed from it."} Archiving or deleting it stops the link.</p>
        </div>
      )}
      {rows.length > 0 && (
        <table className="grid-table share-table">
          <thead><tr><th>Made</th><th>Until</th><th>Who can open</th><th className="num">Opens</th><th>Status</th><th /></tr></thead>
          <tbody>{rows.map((s) => (
            <tr key={s.id}><td className="small">{fmtDateTime(s.createdAt)}<br />{s.createdByName}</td><td className="small">{fmtDateTime(s.expiresAt)}</td><td className="small">{s.signedInOnly ? "Signed-in people" : "Anyone with the link"}{s.note && <><br /><i>{s.note}</i></>}</td>
              <td className="num mono">{s.opens}</td><td><span className={`ready-tag ${s.status === "Active" ? "ok" : "todo"}`}>{s.status}</span></td>
              <td>{s.status === "Active" && <button className="btn ghost danger-text" onClick={() => off(s.id)}>Turn off</button>}</td></tr>
          ))}</tbody>
        </table>
      )}
    </Modal>
  );
}
