import { useEffect, useState } from "react";
import { Link } from "react-router-dom";
import { api } from "../../lib/api";
import { statusTone } from "../../lib/eng";
import { PrintButton } from "../../components/RecordBar";
import { fmtDate } from "../admin/AdminFrame";
import { EngFrame } from "./EngFrame";

type Rev = { id: string; revision: string; status: string; fileName: string; createdAt: string; createdByName: string | null; statusChangedAt: string | null; statusChangedByName: string | null; note: string | null };
type Group = { id: string | null; name: string; drawings: { id: string; drawingNumber: string; title: string | null; revisions: Rev[] }[] };

/** Product lines, then each line's drawings and their revision trail, newest first. Read only. */
export function History() {
  const [groups, setGroups] = useState<Group[] | null>(null);
  const [open, setOpen] = useState<Set<string>>(new Set());
  const [error, setError] = useState("");
  useEffect(() => { api<Group[]>("/api/eng/drawings/history").then((g) => { setGroups(g); setOpen(new Set(g.slice(0, 1).map((x) => x.id ?? "none"))); }).catch((e) => setError(e.message)); }, []);
  const toggle = (k: string) => setOpen((s) => { const n = new Set(s); if (n.has(k)) n.delete(k); else n.add(k); return n; });

  return (
    <EngFrame title="Revision History">
      {error && <div className="error">{error}</div>}
      <div className="list-tools no-print">
        <span className="count">{groups?.reduce((n, g) => n + g.drawings.length, 0) ?? 0} drawings</span>
        <span>
          <button className="btn ghost" onClick={() => setOpen(new Set(groups?.map((g) => g.id ?? "none")))}>Open all</button>{" "}
          <PrintButton />
        </span>
      </div>
      {groups?.length === 0 && <div className="drop-empty"><b>No product lines or drawings yet</b></div>}
      {groups?.map((g) => {
        const k = g.id ?? "none";
        return (
          <section key={k} className={`hist ${open.has(k) ? "open" : ""}`}>
            <button className="hist-head" onClick={() => toggle(k)}>
              <span className="hist-name">{g.name}</span><b>{g.drawings.length} drawings</b><i>{open.has(k) ? "−" : "+"}</i>
            </button>
            {open.has(k) && (
              <div className="hist-body">
                {g.drawings.length === 0 && <p className="muted pad">No drawings in this line.</p>}
                {g.drawings.map((d) => (
                  <div key={d.id} className="hist-dwg">
                    <div className="hist-dwg-head"><Link className="mono b" to={`/engineering/drawings/${d.id}`}>{d.drawingNumber}</Link><span>{d.title}</span></div>
                    <table className="trail">
                      <tbody>{d.revisions.map((r) => (
                        <tr key={r.id}>
                          <td className="mono b">{r.revision || "—"}</td>
                          <td><span className={`stat t-${statusTone(r.status)}`}>{r.status}</span></td>
                          <td>{fmtDate(r.createdAt)}{r.createdByName && ` · ${r.createdByName}`}</td>
                          <td className="muted">{r.statusChangedAt && `${r.status} ${fmtDate(r.statusChangedAt)}${r.statusChangedByName ? ` · ${r.statusChangedByName}` : ""}`}</td>
                          <td className="mono small">{r.fileName}</td>
                          <td>{r.note}</td>
                        </tr>
                      ))}</tbody>
                    </table>
                  </div>
                ))}
              </div>
            )}
          </section>
        );
      })}
    </EngFrame>
  );
}
