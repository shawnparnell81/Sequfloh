import { useEffect, useState } from "react";
import { api } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import { AdminFrame, fmtDate } from "./AdminFrame";

type Run = { id: string; direction: string; kind: string; startedAt: string; finishedAt: string | null; read: number; added: number; updated: number; linked: number; outcome: string; message: string | null; startedByName: string | null };
type Status = {
  configured: boolean; account: string | null; sandbox: boolean; missing: string[]; scope: string; syncEnabled: boolean; syncMinutes: number;
  writeBackEnabled: boolean; writeBackReady: boolean; counts: { kind: string; total: number; linked: number }[]; queued: number; last: Run | null;
};
type Outbox = { id: string; kind: string; externalId: string; recordType: string; status: string; attempts: number; lastError: string | null; erpId: string | null; createdAt: string; createdByName: string; sentAt: string | null };

const KIND: Record<string, string> = { item: "Items → Part Master", vendor: "Vendors → Suppliers", customer: "Customers → Customers", rma: "Return authorizations → Complaints" };

/** Admin · NetSuite: connection status (never secrets), test, pull, the sync log and the write-back queue. */
export function NetSuiteAdmin() {
  const { can } = useAuth();
  const [s, setS] = useState<Status | null>(null);
  const [runs, setRuns] = useState<Run[]>([]);
  const [outbox, setOutbox] = useState<Outbox[]>([]);
  const [msg, setMsg] = useState("");
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  const load = () => {
    api<Status>("/api/netsuite/status").then(setS).catch((e) => setError(e.message));
    api<Run[]>("/api/netsuite/runs").then(setRuns).catch(() => undefined);
    api<Outbox[]>("/api/netsuite/outbox").then(setOutbox).catch(() => undefined);
  };
  useEffect(() => { load(); }, []);
  const act = async (fn: () => Promise<void>) => {
    setBusy(true); setError(""); setMsg("");
    try { await fn(); load(); } catch (e) { setError((e as Error).message); } finally { setBusy(false); }
  };
  const manage = can("erp.manage");
  return (
    <AdminFrame title="NetSuite">
      {error && <div className="error" onClick={() => setError("")}>{error}</div>}
      {msg && <p className="save-note">{msg}</p>}
      {s && <>
        <p className="muted">TORQD connects to NetSuite with OAuth 2.0 client credentials (machine to machine) and a certificate. It reads items, vendors, customers and return authorizations. It writes nothing unless write-back is turned on on the server. Secrets live only in the server settings and are never shown here. Setup steps for your NetSuite administrator: <code>docs/netsuite-setup.md</code>.</p>
        <div className="qms-kpis">
          <div className={`qms-kpi${s.configured ? "" : " t-bad"}`}><b>{s.configured ? "Connected" : "Not set up"}</b>{s.account ? `Account ${s.account}${s.sandbox ? " (sandbox)" : ""}` : "No account yet"}</div>
          <div className="qms-kpi"><b>{s.syncEnabled ? `Every ${s.syncMinutes} min` : "Manual"}</b>Scheduled pull</div>
          <div className="qms-kpi"><b>{s.writeBackEnabled ? (s.writeBackReady ? "On" : "On, needs account and location") : "Off"}</b>Write-back</div>
          <div className={`qms-kpi${s.queued ? " t-bad" : ""}`}><b>{s.queued}</b>Waiting to send</div>
        </div>
        {!s.configured && s.missing.length > 0 && <p>Still to set on the server: {s.missing.map((m) => <code key={m} style={{ marginRight: 8 }}>{m}</code>)}</p>}
        {manage && (
          <div className="qms-moves no-print">
            <button className="btn" disabled={busy || !s.configured} onClick={() => act(async () => {
              const r = await api<{ ok: boolean; subsidiary?: string; error?: string }>("/api/netsuite/test", { method: "POST", body: {} });
              if (r.ok) setMsg(`Connected. NetSuite answered${r.subsidiary ? ` (${r.subsidiary})` : ""}.`); else setError(r.error ?? "NetSuite refused the connection.");
            })}>Test connection</button>
            <button className="btn primary" disabled={busy || !s.configured} onClick={() => act(async () => { await api("/api/netsuite/sync", { method: "POST", body: { full: false } }); setMsg("Pulled from NetSuite."); })}>{busy ? "Working…" : "Pull now"}</button>
            <button className="btn" disabled={busy || !s.configured} onClick={() => confirm("Read every record again from the start? This can take a few minutes.") && act(async () => { await api("/api/netsuite/sync", { method: "POST", body: { full: true } }); setMsg("Full pull finished."); })}>Full pull</button>
            <button className="btn" disabled={busy || !s.configured || !s.writeBackEnabled} onClick={() => act(async () => { await api("/api/netsuite/push", { method: "POST", body: {} }); setMsg("Sent the queue to NetSuite."); })}>Send queued</button>
          </div>
        )}
        <div className="section-label">Records from NetSuite</div>
        <table className="grid-table"><thead><tr><th>What</th><th className="num">Read</th><th className="num">Matched in TORQD</th></tr></thead>
          <tbody>{Object.keys(KIND).map((k) => { const c = s.counts.find((x) => x.kind === k); return <tr key={k} className="static"><td>{KIND[k]}</td><td className="num">{c?.total ?? 0}</td><td className="num">{c?.linked ?? 0}</td></tr>; })}</tbody></table>
      </>}
      <div className="section-label">Sync log</div>
      {runs.length === 0 ? <p className="muted">Nothing has run yet.</p> : (
        <table className="grid-table"><thead><tr><th>Started</th><th>What</th><th className="num">Read</th><th className="num">New</th><th className="num">Updated</th><th className="num">Matched</th><th>Result</th><th>By</th></tr></thead>
          <tbody>{runs.map((r) => <tr key={r.id} className="static"><td>{fmtDate(r.startedAt)}</td><td>{r.direction === "push" ? "Send to NetSuite" : KIND[r.kind] ?? r.kind}</td><td className="num">{r.read}</td><td className="num">{r.added}</td><td className="num">{r.updated}</td><td className="num">{r.linked}</td>
            <td><b className={r.outcome === "ok" ? "t-ok" : r.outcome === "failed" ? "t-bad" : "t-mute"}>{r.outcome}</b>{r.message && <div className="muted">{r.message}</div>}</td><td>{r.startedByName ?? "—"}</td></tr>)}</tbody></table>
      )}
      <div className="section-label">Write-back queue</div>
      {outbox.length === 0 ? <p className="muted">Nothing queued. An MRB scrap disposition can be sent from its NCR.</p> : (
        <table className="grid-table"><thead><tr><th>Queued</th><th>What</th><th>External ID</th><th>Status</th><th className="num">Tries</th><th>NetSuite id</th></tr></thead>
          <tbody>{outbox.map((o) => <tr key={o.id} className="static"><td>{fmtDate(o.createdAt)} · {o.createdByName}</td><td>{o.recordType}</td><td className="mono">{o.externalId}</td>
            <td><b className={o.status === "sent" ? "t-ok" : o.status === "failed" ? "t-bad" : "t-warn"}>{o.status}</b>{o.lastError && <div className="muted">{o.lastError}</div>}</td><td className="num">{o.attempts}</td><td className="mono">{o.erpId ?? "—"}</td></tr>)}</tbody></table>
      )}
    </AdminFrame>
  );
}
