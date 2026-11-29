import { useEffect, useMemo, useState } from "react";
import { api } from "../../lib/api";
import { PARITY_RUN } from "../../lib/parityResults";
import { AdminFrame } from "./AdminFrame";

type Check = { key: string; group: string; label: string; state: "ok" | "todo" | "warn"; detail: string };
type Count = { label: string; count: number };
const STATE_TEXT = { ok: "Ready", todo: "To do", warn: "Fix first" } as const;
const RESULT_TEXT: Record<string, string> = { pass: "Passed", FAIL: "Failed", screen: "On screen", "not built": "Not built" };

/** Admin: is this copy ready to take over from QualGuard IQ? Read-only; nothing here deploys or changes anything. */
export function Switchover() {
  const [data, setData] = useState<{ checks: Check[]; counts: Count[] } | null>(null);
  const [error, setError] = useState("");
  const [show, setShow] = useState<"open" | "all">("open");
  useEffect(() => { api<{ checks: Check[]; counts: Count[] }>("/api/admin/switchover").then(setData).catch((e) => setError(e.message)); }, []);
  const results: readonly { record: string; action: string; result: string; detail: string }[] = PARITY_RUN.results;
  const tally = useMemo(() => results.reduce<Record<string, number>>((a, r) => ({ ...a, [r.result]: (a[r.result] ?? 0) + 1 }), {}), [results]);
  const rows = show === "open" ? results.filter((r) => r.result !== "pass") : results;

  return (
    <AdminFrame title="Switch-over">
      <div className="callout no-print"><b>Prepared, not started.</b> Switching the live service over waits for Shawn's go. Nothing on this page deploys, moves data or connects to QualGuard IQ, Sequfloh or Render. The full plan is in <span className="mono">docs/switch-over.md</span>.</div>
      {error && <div className="error">{error}</div>}

      <h2 className="sec-h">Readiness on this copy</h2>
      <div className="ready-list">
        {data?.checks.map((c) => (
          <div key={c.key} className={`ready-row ${c.state}`}>
            <span className={`ready-tag ${c.state}`}>{STATE_TEXT[c.state]}</span>
            <div><b>{c.label}</b> <small className="ready-group">{c.group}</small><p>{c.detail}</p></div>
          </div>
        ))}
      </div>

      <h2 className="sec-h">Function parity check</h2>
      <p className="small">Last run {PARITY_RUN.ranAt} on a local copy with fake data (<span className="mono">tools/parity-check</span>).</p>
      <div className="pm-tools">
        <div className="chips-filter">
          <button className={show === "open" ? "on" : ""} onClick={() => setShow("open")}>Needs a look <b>{results.length - (tally.pass ?? 0)}</b></button>
          <button className={show === "all" ? "on" : ""} onClick={() => setShow("all")}>All <b>{results.length}</b></button>
        </div>
        <span className="count">{tally.pass ?? 0} passed · {tally.FAIL ?? 0} failed · {tally.screen ?? 0} on screen · {tally["not built"] ?? 0} not built</span>
      </div>
      <table className="grid-table">
        <thead><tr><th>Record</th><th>Action</th><th>Result</th><th>Detail</th></tr></thead>
        <tbody>
          {rows.map((r, i) => (
            <tr key={i}><td>{r.record}</td><td className="b">{r.action}</td><td><span className={`ready-tag ${r.result === "pass" ? "ok" : r.result === "not built" || r.result === "FAIL" ? "warn" : "todo"}`}>{RESULT_TEXT[r.result] ?? r.result}</span></td><td className="small">{r.detail}</td></tr>
          ))}
        </tbody>
      </table>

      <h2 className="sec-h">Records in this database</h2>
      <div className="count-grid">
        {data?.counts.map((c) => <div key={c.label}><b className="mono">{c.count.toLocaleString("en-US")}</b><small>{c.label}</small></div>)}
      </div>
      <p className="small">After the data move these are checked against the counts in the fresh QualGuard IQ and Sequfloh exports.</p>
    </AdminFrame>
  );
}
