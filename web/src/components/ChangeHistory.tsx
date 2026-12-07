import { useEffect, useState } from "react";
import { api, type AuditChange, type AuditRec } from "../lib/api";
import { fmtDateTime } from "../lib/dates";

const GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

/** The old and new value of each field a save changed. */
export function ChangeList({ changes }: { changes: AuditChange[] }) {
  if (changes.length === 0) return null;
  return (
    <ul className="chg-list">
      {changes.map((c, i) => (
        <li key={i}>
          <b>{c.f}</b>
          {c.o === undefined && c.n === undefined ? null : <>: <span className="chg-old">{c.o ?? "(blank)"}</span> <span className="chg-arrow">→</span> <span className="chg-new">{c.n ?? "(blank)"}</span></>}
        </li>
      ))}
    </ul>
  );
}

/** Every create, edit, delete and cancel on this record: when, who, and what changed. Newest first. Nobody can edit or remove a line. */
export function ChangeHistory({ type, id, refresh }: { type: string; id: string | undefined; refresh?: unknown }) {
  const [rows, setRows] = useState<AuditRec[] | null>(null);
  const [all, setAll] = useState(false);
  const [error, setError] = useState("");
  const [tick, setTick] = useState(0);
  useEffect(() => {
    let t: number | undefined;
    const on = () => { window.clearTimeout(t); t = window.setTimeout(() => setTick((n) => n + 1), 600); };
    window.addEventListener("torqd-saved", on);
    return () => { window.removeEventListener("torqd-saved", on); window.clearTimeout(t); };
  }, []);
  useEffect(() => {
    if (!id || !GUID.test(id)) return;
    api<AuditRec[]>(`/api/history?type=${encodeURIComponent(type)}&id=${id}`).then(setRows).catch((e) => setError(e.message));
  }, [type, id, refresh, tick]);
  if (!id || !GUID.test(id)) return null;
  const shown = rows && !all ? rows.slice(0, 15) : rows;
  return (
    <section className="chg-history no-print">
      <div className="section-label">Change history {rows && <span className="count">{rows.length}</span>}</div>
      {error && <div className="error">{error}</div>}
      {rows?.length === 0 && <p className="muted">No changes recorded yet. Changes made from now on are listed here.</p>}
      {shown && shown.length > 0 && (
        <table className="grid-table">
          <thead><tr><th>When</th><th>Who</th><th>What changed</th></tr></thead>
          <tbody>
            {shown.map((a) => (
              <tr key={a.id} className="static">
                <td className="mono nowrap">{fmtDateTime(a.at)}</td>
                <td>{a.userName ?? "System"}</td>
                <td>{a.summary}<ChangeList changes={a.changes} /></td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
      {rows && rows.length > 15 && <button className="btn ghost" onClick={() => setAll(!all)}>{all ? "Show fewer" : `Show all ${rows.length}`}</button>}
    </section>
  );
}
