import { useCallback, useEffect, useState } from "react";
import { api, upload } from "../../lib/api";
import { fmtYmd } from "../../lib/dates";
import type { TesterFilesInfo } from "../../lib/wo";

const EMPTY = { resultColumn: "", passValues: "", valueColumns: "", batchColumn: "", dateColumn: "" };

/** Tester result files on a work order: upload (CSV, XLSX, PDF, TXT), see what was read, remove, and say which columns hold the result. */
export function TesterFilesPanel({ workOrderId, canAdd, canEdit, onChange }: { workOrderId: string; canAdd: boolean; canEdit: boolean; onChange: () => void }) {
  const base = `/api/wo/${workOrderId}`;
  const [info, setInfo] = useState<TesterFilesInfo | null>(null);
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  const [batch, setBatch] = useState("");
  const [testDate, setTestDate] = useState("");
  const [setup, setSetup] = useState(false);
  const [cols, setCols] = useState(EMPTY);

  const load = useCallback(async () => {
    try { setInfo(await api<TesterFilesInfo>(`${base}/tester-files`)); } catch (e) { setError((e as Error).message); }
  }, [base]);
  useEffect(() => { void load(); }, [load]);

  const run = async (fn: () => Promise<void>) => {
    setBusy(true);
    try { await fn(); setError(""); await load(); onChange(); } catch (e) { setError((e as Error).message); } finally { setBusy(false); }
  };
  const add = (files: FileList) => run(async () => {
    const fd = new FormData(); [...files].forEach((x) => fd.append("files", x));
    if (batch.trim()) fd.append("batch", batch.trim());
    if (testDate) fd.append("testDate", testDate);
    const r = await upload<{ results: { outcome: string; message: string | null }[] }>(`${base}/tester-files`, fd);
    const bad = r.results.filter((x) => x.outcome !== "created");
    if (bad.length) throw new Error(bad.map((b) => b.message).join(" "));
    setBatch(""); setTestDate("");
  });
  const openSetup = () => {
    if (!info) return;
    const c = info.columns;
    setCols({ resultColumn: c.resultColumn ?? "", passValues: c.passValues, valueColumns: c.valueColumns, batchColumn: c.batchColumn ?? "", dateColumn: c.dateColumn ?? "" });
    setSetup(true);
  };
  const saveCols = () => run(async () => { await api(`${base}/test-columns`, { method: "PUT", body: cols }); setSetup(false); });

  if (!info || (info.files.length === 0 && !canAdd)) return null;
  const sum = (k: "tested" | "passed" | "failed") => info.files.reduce((a, t) => a + (t[k] ?? 0), 0);
  return (
    <>
      <div className="section-label">Tester files <span className="count">{info.files.length}</span></div>
      <div className="tester">
        {error && <div className="error" role="alert">{error}</div>}
        {info.files.length === 0 ? <div className="muted">No tester files yet. Upload a CSV, XLSX, PDF or TXT result file and it is counted for the chargeback.</div> : (
          <table className="grid">
            <thead><tr><th>File</th><th>Batch</th><th>Test date</th><th className="num">Tested</th><th className="num">Pass</th><th className="num">Fail</th><th /></tr></thead>
            <tbody>{info.files.map((t) => (
              <tr key={t.id}>
                <td><a href={`/api/wo-files/${t.fileId}/content`}>{t.fileName}</a></td><td>{t.batch ?? ""}</td><td>{t.testDate ? fmtYmd(t.testDate) : ""}</td>
                <td className="num mono">{t.tested ?? "not read"}</td><td className="num mono">{t.passed ?? ""}</td><td className="num mono">{t.failed ?? ""}</td>
                <td>{canEdit && <button className="mini ghost" disabled={busy} onClick={() => { if (confirm(`Remove ${t.fileName} from this order?`)) void run(async () => { await api(`${base}/tester-files/${t.id}`, { method: "DELETE" }); }); }}>Remove</button>}</td>
              </tr>))}</tbody>
            <tfoot><tr><td>Total</td><td /><td /><td className="num mono">{sum("tested")}</td><td className="num mono">{sum("passed")}</td><td className="num mono">{sum("failed")}</td><td /></tr></tfoot>
          </table>
        )}
        {canAdd && (
          <div className="tester-add">
            <label>Batch <small>optional</small><input value={batch} maxLength={100} onChange={(e) => setBatch(e.target.value)} /></label>
            <label>Test date <small>optional</small><input type="date" value={testDate} onChange={(e) => setTestDate(e.target.value)} /></label>
            <label className="btn ghost attach">+ Add tester files<input type="file" multiple hidden accept=".csv,.xlsx,.pdf,.txt" disabled={busy} onChange={(e) => { if (e.target.files?.length) void add(e.target.files); e.target.value = ""; }} /></label>
            <button className="mini ghost" onClick={() => (setup ? setSetup(false) : openSetup())}>{setup ? "Hide column setup" : "Result column setup"}</button>
          </div>
        )}
        {setup && canAdd && (
          <div>
            <div className="tester-cols">
              <label>Result column <small>name of the column that says pass or fail; blank = find it</small><input value={cols.resultColumn} onChange={(e) => setCols({ ...cols, resultColumn: e.target.value })} /></label>
              <label>Values that count as a pass <small>comma separated; blank = {info.defaultPassValues.join(", ")}</small><input value={cols.passValues} onChange={(e) => setCols({ ...cols, passValues: e.target.value })} /></label>
              <label>Measured value columns <small>comma separated; min, average and max are shown</small><input value={cols.valueColumns} onChange={(e) => setCols({ ...cols, valueColumns: e.target.value })} /></label>
              <label>Batch column <small>optional</small><input value={cols.batchColumn} onChange={(e) => setCols({ ...cols, batchColumn: e.target.value })} /></label>
              <label>Date column <small>optional</small><input value={cols.dateColumn} onChange={(e) => setCols({ ...cols, dateColumn: e.target.value })} /></label>
            </div>
            <button className="btn" disabled={busy} onClick={() => void saveCols()}>Save and read the files again</button>
          </div>
        )}
      </div>
    </>
  );
}
