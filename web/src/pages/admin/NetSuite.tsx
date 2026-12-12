import { useEffect, useState } from "react";
import { api } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import { AdminFrame, fmtDate } from "./AdminFrame";

type ProfileName = "sandbox" | "production";
type Profile = {
  profile: ProfileName; enabled: boolean; accountId: string; authMethod: "m2m" | "tba";
  scopeRestWebServices: boolean; scopeRestlets: boolean; restletScriptId: string; restletDeployId: string;
  clientIdMask: string | null; certificateIdMask: string | null; hasPrivateKey: boolean;
  consumerKeyMask: string | null; hasConsumerSecret: boolean; tokenIdMask: string | null; hasTokenSecret: boolean;
  hasCertificate: boolean; certificateNotAfter: string | null; configured: boolean;
  suiteTalkHost: string | null; restletUrl: string | null;
};
type Settings = { active: ProfileName | null; profiles: Profile[] };
type Run = { id: string; direction: string; kind: string; startedAt: string; finishedAt: string | null; read: number; added: number; updated: number; linked: number; outcome: string; message: string | null; startedByName: string | null };
type NsStatus = { configured: boolean; enabled: boolean; account: string | null; sandbox: boolean; syncMinutes: number; writeBackEnabled: boolean; writeBackReady: boolean; counts: { kind: string; total: number; linked: number }[]; queued: number };
type Outbox = { id: string; kind: string; externalId: string; recordType: string; status: string; attempts: number; lastError: string | null; erpId: string | null; createdAt: string; createdByName: string; sentAt: string | null };
const KIND: Record<string, string> = { item: "Items → Part Master", vendor: "Vendors → Suppliers", customer: "Customers → Customers", rma: "Return authorizations → Complaints" };
type Draft = Profile & {
  clientId: string; certificateId: string; privateKeyPem: string;
  consumerKey: string; consumerSecret: string; tokenId: string; tokenSecret: string;
};
type Step = { ok: boolean; message: string; code?: string | null };
type TestResult = { ok: boolean; auth: Step; read: Step | null };

const emptyDraft = (p: Profile): Draft => ({ ...p, clientId: "", certificateId: "", privateKeyPem: "", consumerKey: "", consumerSecret: "", tokenId: "", tokenSecret: "" });

/** Admin · NetSuite. Connection settings only. Inventory, warehouse, shipping and receiving stay in NetSuite. */
export function NetSuiteAdmin() {
  const { can } = useAuth();
  const manage = can("settings.manage") || can("roles.manage");
  const [settings, setSettings] = useState<Settings | null>(null);
  const [editing, setEditing] = useState<ProfileName>("sandbox");
  const [active, setActive] = useState<ProfileName | null>(null);
  const [drafts, setDrafts] = useState<Record<ProfileName, Draft> | null>(null);
  const [runs, setRuns] = useState<Run[]>([]);
  const [outbox, setOutbox] = useState<Outbox[]>([]);
  const [status, setStatus] = useState<NsStatus | null>(null);
  const [msg, setMsg] = useState("");
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  const [result, setResult] = useState<TestResult | null>(null);
  const [kind, setKind] = useState("p256");
  const load = () => {
    api<Settings>("/api/netsuite/settings").then((s) => {
      setSettings(s);
      setActive(s.active);
      setDrafts((d) => d ?? { sandbox: emptyDraft(s.profiles.find((p) => p.profile === "sandbox")!), production: emptyDraft(s.profiles.find((p) => p.profile === "production")!) });
    }).catch((e) => setError(e.message));
    api<Run[]>("/api/netsuite/runs").then(setRuns).catch(() => undefined);
    api<Outbox[]>("/api/netsuite/outbox").then(setOutbox).catch(() => undefined);
    api<NsStatus>("/api/netsuite/status").then(setStatus).catch(() => undefined);
  };
  useEffect(() => { load(); }, []);
  const draft = drafts?.[editing];
  const savedProfile = settings?.profiles.find((p) => p.profile === editing);
  const callsOn = savedProfile?.enabled === true && savedProfile.configured;
  const set = (patch: Partial<Draft>) => setDrafts((d) => d ? { ...d, [editing]: { ...d[editing], ...patch } } : d);
  const chooseActive = async (profile: ProfileName) => {
    setBusy(true); setError("");
    try { const s = await api<Settings>("/api/netsuite/active", { method: "PUT", body: { profile } }); setSettings(s); setActive(s.active); }
    catch (e) { setError((e as Error).message); } finally { setBusy(false); }
  };
  const save = async () => {
    if (!draft) return;
    setBusy(true); setError(""); setMsg(""); setResult(null);
    try {
      const s = await api<Settings>("/api/netsuite/settings", { method: "PUT", body: { profile: draft } });
      setSettings(s);
      setActive(s.active);
      const saved = editing;
      setDrafts((d) => {
        if (!d) return d;
        const server = s.profiles.find((p) => p.profile === saved)!;
        return { ...d, [saved]: emptyDraft(server) };
      });
      setMsg("Saved.");
    } catch (e) { setError((e as Error).message); } finally { setBusy(false); }
  };
  const test = async () => {
    setBusy(true); setError(""); setMsg(""); setResult(null);
    try { setResult(await api<TestResult>("/api/netsuite/test", { method: "POST", body: { profile: editing } })); load(); }
    catch (e) { setError((e as Error).message); } finally { setBusy(false); }
  };
  const generate = async () => {
    setBusy(true); setError(""); setMsg("");
    try {
      const r = await api<{ pem: string; certificateNotAfter: string; certificateIdCleared: boolean }>("/api/netsuite/certificate", { method: "POST", body: { profile: editing, kind } });
      downloadPem(r.pem);
      const s = await api<Settings>("/api/netsuite/settings");
      const generated = editing;
      setSettings(s);
      setDrafts((d) => {
        if (!d) return d;
        const server = s.profiles.find((p) => p.profile === generated)!;
        return { ...d, [generated]: { ...d[generated], hasPrivateKey: server.hasPrivateKey, hasCertificate: server.hasCertificate, certificateNotAfter: server.certificateNotAfter, certificateId: "", certificateIdMask: server.certificateIdMask, privateKeyPem: "" } };
      });
      setMsg(r.certificateIdCleared
        ? "Certificate created and downloaded. The previous certificate ID was cleared so sign-in does not use the old one. Upload this file in NetSuite, then paste the new Certificate ID and save."
        : "Certificate created. The public certificate downloaded. Upload that file in NetSuite, then paste the Certificate ID. The private key stays here.");
    } catch (e) { setError((e as Error).message); } finally { setBusy(false); }
  };
  const downloadSaved = async () => {
    setError("");
    const res = await fetch(`/api/netsuite/certificate?profile=${editing}`, { credentials: "same-origin", headers: { "X-Torqd": "1" } });
    if (!res.ok) { setError("There is no certificate to download yet."); return; }
    downloadPem(await res.text());
  };
  const onKeyFile = async (file: File | undefined) => {
    if (!file) return;
    set({ privateKeyPem: await file.text() });
  };
  return (
    <AdminFrame title="NetSuite" actions={manage ? <button className="btn primary" disabled={busy || !draft} onClick={save}>Save</button> : undefined}>
      {error && <div className="error" onClick={() => setError("")}>{error}</div>}
      {msg && <p className="save-note">{msg}</p>}
      <p className="muted">Inventory, warehouse, shipping and receiving stay in NetSuite. Pulls and write-backs stay off until Enabled is ticked and saved.</p>
      {draft && settings && <>
        <div className="setting-row">
          <div><b>Connection you are editing</b><small>Switching this only changes the form. It does not change which connection is active.</small></div>
          <label className="check"><input type="radio" name="ns-edit" checked={editing === "sandbox"} onChange={() => { setEditing("sandbox"); setResult(null); }} /> Sandbox</label>
          <label className="check"><input type="radio" name="ns-edit" checked={editing === "production"} onChange={() => { setEditing("production"); setResult(null); }} /> Production</label>
        </div>
        <div className="setting-row">
          <div><b>Active connection</b><small>Only this one is used by the schedule. It changes only when you choose it here.{active ? "" : " None is active yet."}</small></div>
          <label className="check"><input type="radio" name="ns-active" checked={active === "sandbox"} onChange={() => chooseActive("sandbox")} /> Sandbox</label>
          <label className="check"><input type="radio" name="ns-active" checked={active === "production"} onChange={() => chooseActive("production")} /> Production</label>
        </div>
        {manage ? <div className="company-form">
          <div className="setting-row">
            <div><b>Enabled</b><small>Starts unticked. While it is off, nothing calls NetSuite. After you save it on, pull and the schedule can run.</small></div>
            <label className="check"><input type="checkbox" checked={draft.enabled} onChange={(e) => set({ enabled: e.target.checked })} aria-label="Enabled" /> Enabled</label>
          </div>
          <div className="setting-row">
            <div><b>Account ID</b><small>As NetSuite shows it. A sandbox id such as 1234567_SB1 is called at 1234567-sb1.suitetalk.api.netsuite.com.</small></div>
            <input className="mono" value={draft.accountId} maxLength={40} autoComplete="off" onChange={(e) => set({ accountId: e.target.value })} aria-label="Account ID" />
          </div>
          {draft.accountId.trim() && <p className="muted">SuiteTalk host {hostFor(draft.accountId)}.suitetalk.api.netsuite.com · token realm {realmFor(draft.accountId)}</p>}
          <div className="setting-row">
            <div><b>Sign-in method</b><small>OAuth 2.0 machine-to-machine uses a certificate. Token-based authentication uses a consumer key and a token.</small></div>
            <label className="check"><input type="radio" name="ns-auth" checked={draft.authMethod === "m2m"} onChange={() => set({ authMethod: "m2m" })} /> OAuth 2.0 machine-to-machine</label>
            <label className="check"><input type="radio" name="ns-auth" checked={draft.authMethod === "tba"} onChange={() => set({ authMethod: "tba" })} /> Token-based authentication</label>
          </div>
          {draft.authMethod === "m2m" ? <>
            <div className="setting-row">
              <div><b>Scope</b><small>Sent on the sign-in token. Tick the same boxes that are ticked on the NetSuite integration record.</small></div>
              <label className="check"><input type="checkbox" checked={draft.scopeRestWebServices} onChange={(e) => set({ scopeRestWebServices: e.target.checked })} /> REST Web Services</label>
              <label className="check"><input type="checkbox" checked={draft.scopeRestlets} onChange={(e) => set({ scopeRestlets: e.target.checked })} /> RESTlets</label>
            </div>
            <Secret label="Client ID" help="From the integration record. Shown here only as the last four characters after you save." value={draft.clientId} mask={draft.clientIdMask} onChange={(clientId) => set({ clientId })} />
            <Secret label="Certificate ID" help="From the OAuth 2.0 Client Credentials (M2M) Setup list, after the certificate is mapped. This is the JWT kid." value={draft.certificateId} mask={draft.certificateIdMask} onChange={(certificateId) => set({ certificateId })} />
            <div className="setting-row">
              <div><b>Private key</b><small>{draft.hasPrivateKey ? "A private key is saved and is not shown again. Paste or upload a new one to replace it." : "Paste the PEM private key, or upload the .pem file. It is stored encrypted."}</small></div>
              <textarea rows={4} className="mono" value={draft.privateKeyPem} autoComplete="off" spellCheck={false} aria-label="Private key" onChange={(e) => set({ privateKeyPem: e.target.value })} />
              <label className="btn ghost">Upload key<input type="file" accept=".pem,.key,.txt" hidden onChange={(e) => { onKeyFile(e.target.files?.[0]); e.target.value = ""; }} /></label>
            </div>
            <div className="setting-row">
              <div><b>Create a certificate</b><small>TORQ'D makes the key pair and a self-signed certificate, keeps the private key, and downloads the public certificate for you to upload in NetSuite. {draft.certificateNotAfter ? `The saved certificate expires ${fmtDate(draft.certificateNotAfter)}.` : "No certificate is stored yet."}</small></div>
              <select value={kind} onChange={(e) => setKind(e.target.value)} aria-label="Certificate key type">
                <option value="p256">EC P-256 (ES256)</option>
                <option value="p384">EC P-384 (ES384)</option>
                <option value="p521">EC P-521 (ES512)</option>
                <option value="rsa4096">RSA 4096 (PS256)</option>
                <option value="rsa3072">RSA 3072 (PS256)</option>
              </select>
              <button className="btn" type="button" disabled={busy} onClick={generate}>Generate</button>
              {draft.hasCertificate && <button className="btn" type="button" disabled={busy} onClick={downloadSaved}>Download public certificate</button>}
            </div>
          </> : <>
            <Secret label="Consumer key" help="From the integration record. Shown only once there, and only as the last four characters here after you save." value={draft.consumerKey} mask={draft.consumerKeyMask} onChange={(consumerKey) => set({ consumerKey })} />
            <Secret label="Consumer secret" help="From the integration record. After you save, TORQ'D only shows that it is set." value={draft.consumerSecret} mask={draft.hasConsumerSecret ? "Saved" : null} secret onChange={(consumerSecret) => set({ consumerSecret })} />
            <Secret label="Token ID" help="From Setup > Users/Roles > Access Tokens. Shown only as the last four characters after you save." value={draft.tokenId} mask={draft.tokenIdMask} onChange={(tokenId) => set({ tokenId })} />
            <Secret label="Token secret" help="From the access token. After you save, TORQ'D only shows that it is set." value={draft.tokenSecret} mask={draft.hasTokenSecret ? "Saved" : null} secret onChange={(tokenSecret) => set({ tokenSecret })} />
          </>}
          <div className="setting-row">
            <div><b>RESTlet script id</b><small>Optional. The script number in the RESTlet URL. Leave blank if you are not calling a RESTlet.</small></div>
            <input className="mono" value={draft.restletScriptId} maxLength={20} inputMode="numeric" onChange={(e) => set({ restletScriptId: e.target.value })} aria-label="RESTlet script id" />
          </div>
          <div className="setting-row">
            <div><b>RESTlet deploy id</b><small>Optional. The deploy number in the RESTlet URL.</small></div>
            <input className="mono" value={draft.restletDeployId} maxLength={20} inputMode="numeric" onChange={(e) => set({ restletDeployId: e.target.value })} aria-label="RESTlet deploy id" />
          </div>
          {draft.restletScriptId.trim() && draft.restletDeployId.trim() && draft.accountId.trim() && <p className="muted">RESTlet URL {`https://${hostFor(draft.accountId)}.restlets.api.netsuite.com/app/site/hosting/restlet.nl?script=${encodeURIComponent(draft.restletScriptId.trim())}&deploy=${encodeURIComponent(draft.restletDeployId.trim())}`}</p>}
          <div className="qms-moves no-print">
            {!callsOn && <p className="muted">Turn on Enabled and save before testing, pulling, or sending. Nothing is called while it is off.</p>}
            <button className="btn" type="button" disabled={busy || !callsOn} onClick={test}>Test connection</button>
            <button className="btn primary" type="button" disabled={busy || !callsOn} onClick={async () => { setBusy(true); setError(""); try { await api("/api/netsuite/sync", { method: "POST", body: { full: false, profile: editing } }); setMsg("Pulled from NetSuite."); load(); } catch (e) { setError((e as Error).message); } finally { setBusy(false); } }}>{busy ? "Working…" : "Pull now"}</button>
            <button className="btn" type="button" disabled={busy || !callsOn} onClick={() => confirm("Read every record again from the start? This can take a few minutes.") && (async () => { setBusy(true); setError(""); try { await api("/api/netsuite/sync", { method: "POST", body: { full: true, profile: editing } }); setMsg("Full pull finished."); load(); } catch (e) { setError((e as Error).message); } finally { setBusy(false); } })()}>Full pull</button>
            <button className="btn" type="button" disabled={busy || !callsOn || !status?.writeBackEnabled} onClick={async () => { setBusy(true); setError(""); try { await api("/api/netsuite/push", { method: "POST", body: { profile: editing } }); setMsg("Sent the queue to NetSuite."); load(); } catch (e) { setError((e as Error).message); } finally { setBusy(false); } }}>Send queued</button>
          </div>
          {result && <div>
            <p><b>Sign-in: {result.auth.ok ? "Succeeded" : "Failed"}.</b> {result.auth.message}</p>
            {result.read && <p><b>Read: {result.read.ok ? "Succeeded" : "Failed"}.</b> {result.read.message}</p>}
          </div>}
        </div> : <Summary p={settings.profiles.find((p) => p.profile === editing)!} />}
        {status && <>
          <div className="section-label">Records from NetSuite</div>
          <table className="grid-table"><thead><tr><th>What</th><th className="num">Read</th><th className="num">Matched in TORQD</th></tr></thead>
            <tbody>{Object.keys(KIND).map((k) => { const c = status.counts.find((x) => x.kind === k); return <tr key={k} className="static"><td>{KIND[k]}</td><td className="num">{c?.total ?? 0}</td><td className="num">{c?.linked ?? 0}</td></tr>; })}</tbody></table>
        </>}
        <div className="section-label">Sync log</div>
        {runs.length === 0 ? <p className="muted">Nothing has run yet.</p> : (
          <table className="grid-table"><thead><tr><th>Started</th><th>What</th><th className="num">Read</th><th className="num">New</th><th className="num">Updated</th><th className="num">Matched</th><th>Result</th><th>By</th></tr></thead>
            <tbody>{runs.map((r) => <tr key={r.id} className="static"><td>{fmtDate(r.startedAt)}</td><td>{r.direction === "push" ? "Send to NetSuite" : KIND[r.kind] ?? r.kind}</td><td className="num">{r.read}</td><td className="num">{r.added}</td><td className="num">{r.updated}</td><td className="num">{r.linked}</td>
              <td><b className={r.outcome === "ok" ? "t-ok" : r.outcome === "failed" ? "t-bad" : "t-mute"}>{r.outcome}</b>{r.message && <div className="muted">{r.message}</div>}</td><td>{r.startedByName ?? "—"}</td></tr>)}</tbody></table>
        )}
        <div className="section-label">Write-back queue</div>
        {outbox.length === 0 ? <p className="muted">Nothing queued. An MRB scrap disposition can be sent from its NCR once Enabled is on.</p> : (
          <table className="grid-table"><thead><tr><th>Queued</th><th>What</th><th>External ID</th><th>Status</th><th className="num">Tries</th><th>NetSuite id</th></tr></thead>
            <tbody>{outbox.map((o) => <tr key={o.id} className="static"><td>{fmtDate(o.createdAt)} · {o.createdByName}</td><td>{o.recordType}</td><td className="mono">{o.externalId}</td>
              <td><b className={o.status === "sent" ? "t-ok" : o.status === "failed" ? "t-bad" : "t-warn"}>{o.status}</b>{o.lastError && <div className="muted">{o.lastError}</div>}</td><td className="num">{o.attempts}</td><td className="mono">{o.erpId ?? "—"}</td></tr>)}</tbody></table>
        )}
        <SetupHelp />
      </>}
    </AdminFrame>
  );
}

function Secret({ label, help, value, mask, secret, onChange }: { label: string; help: string; value: string; mask: string | null; secret?: boolean; onChange: (v: string) => void }) {
  return (
    <div className="setting-row">
      <div><b>{label}</b><small>{help}{mask ? ` Saved value: ${mask}.` : ""}</small></div>
      <input className="mono" type={secret ? "password" : "text"} value={value} autoComplete="off" aria-label={label} onChange={(e) => onChange(e.target.value)} />
    </div>
  );
}

function Summary({ p }: { p: Profile }) {
  return <div className="company-form">
    <p>{p.enabled ? "Enabled." : "Not enabled."} {p.configured ? "The fields for a test are filled in." : "The fields for a test are not filled in yet."}</p>
    <p>Account {p.accountId || "not set"}{p.suiteTalkHost ? ` · ${p.suiteTalkHost}` : ""}</p>
    <p>Sign-in {p.authMethod === "tba" ? "token-based authentication" : "OAuth 2.0 machine-to-machine"}.</p>
    {p.certificateNotAfter && <p>Certificate expires {fmtDate(p.certificateNotAfter)}.</p>}
  </div>;
}

function hostFor(accountId: string) { return accountId.trim().toLowerCase().replaceAll("_", "-"); }
function realmFor(accountId: string) { return accountId.trim().toUpperCase().replaceAll("-", "_"); }
function downloadPem(pem: string) {
  const a = document.createElement("a");
  a.href = URL.createObjectURL(new Blob([pem], { type: "application/x-pem-file" }));
  a.download = "torqd-netsuite-public.pem";
  a.click();
  URL.revokeObjectURL(a.href);
}

function SetupHelp() {
  return (
    <details className="company-form" open>
      <summary className="section-label">Setup help</summary>
      <div className="setting-row"><div>
        <b>Account ID</b>
        <small>It is the start of the NetSuite web address. Production looks like 1234567. Sandbox and Release Preview ids contain an underscore, for example 1234567_SB1. In the address TORQ'D calls, the underscore becomes a hyphen and the letters become lowercase, so 1234567_SB1 is 1234567-sb1.suitetalk.api.netsuite.com. You can also read the Account ID at Setup &gt; Company &gt; Company Information. The token realm keeps the underscore and uses capitals: 1234567_SB1.</small>
      </div></div>
      <div className="setting-row"><div>
        <b>Enabled</b>
        <small>Leave this unticked until you want this connection saved as on. Unticked is how it starts. Ticking it does not sync, and it does not create records.</small>
      </div></div>
      <div className="setting-row"><div>
        <b>OAuth 2.0 machine-to-machine</b>
        <small>1. Setup &gt; Company &gt; Enable Features. SuiteCloud subtab, Manage Authentication: tick OAuth 2.0. If you will call RESTlets, also tick Client SuiteScript and Server SuiteScript on that subtab. 2. Setup &gt; Company &gt; Setup Tasks &gt; Enable Features. SuiteCloud subtab, SuiteTalk (Web Services): tick REST Web Services. On the Analytics subtab, tick SuiteAnalytics Workbook. 3. Setup &gt; Users/Roles &gt; Manage Roles. Open the role. Permissions subtab, Setup subtab: add Log in using OAuth 2.0 Access Tokens at Full, and REST Web Services at Full. Permissions subtab, Reports subtab: add SuiteAnalytics Workbook at Edit. Permissions subtab, Lists subtab: add Subsidiaries at View. Do not use the Administrator role for the integration user. 4. Setup &gt; Integration &gt; Manage Integrations &gt; New. State: Enabled. Authentication subtab: tick Client Credentials (Machine to Machine) Grant. Tick REST Web Services, and tick RESTlets only if you ticked RESTlets here. Leave Token-based Authentication unticked for this method. Save and copy the Client ID. It is shown only that once. This sign-in does not send the client secret. 5. The certificate mapping is created by an Administrator, or by a role with OAuth 2.0 Authorized Applications Management. That permission requires two-factor authentication. Go to Setup &gt; Integration &gt; Manage Authentication &gt; OAuth 2.0 Client Credentials (M2M) Setup, Create New. Choose the entity, the role, and this application, and upload the public certificate. You can have five active certificates for each integration, entity, and role. A revoked or expired certificate cannot be reused. Make a new mapping. Copy the Certificate ID into this page. The default certificate TORQ'D generates is EC P-256 (ES256). RSA is RSA-PSS. .NET's PSS salt length is the SHA-256 hash length (32 bytes). Oracle's OpenSSL sample uses salt length 64, which this app cannot set. If NetSuite rejects a TORQ'D RSA certificate, use the OpenSSL command below and paste that private key here. A sandbox mapping is cleared when the sandbox is refreshed, and it is not copied from production, so set the mapping up in each account.</small>
      </div></div>
      <div className="setting-row"><div>
        <b>Token-based authentication</b>
        <small>Use this only for an integration that already exists. Starting in NetSuite 2027.1, new TBA integrations cannot be created for REST web services, SOAP, or RESTlets. Support for existing TBA integrations is planned to end, tentatively in 2028.2. 1. Setup &gt; Company &gt; Enable Features. SuiteCloud tab, Manage Authentication: tick Token-based Authentication. 2. Setup &gt; Integration &gt; Manage Integrations &gt; New. Authentication tab: tick Token-based Authentication. Save and copy the consumer key and consumer secret. They are shown only that once. 3. Setup &gt; Users/Roles &gt; Access Tokens &gt; New. Choose the application, the user, and the role. Copy the token ID and token secret. They are shown only that once. 4. The role needs, at Setup &gt; Users/Roles &gt; User Management &gt; Manage Roles: Setup subtab, REST Web Services at Full and Log in using Access Tokens at Full; Reports subtab, SuiteAnalytics Workbook at Edit; Lists subtab, Subsidiaries at View. The realm sent with each call is the account ID in capitals with an underscore, for example 1234567_SB1.</small>
      </div></div>
      <div className="setting-row"><div>
        <b>RESTlet script and deploy</b>
        <small>Optional. They are the script and deploy numbers in the RESTlet's URL: https://&lt;account id&gt;.restlets.api.netsuite.com/app/site/hosting/restlet.nl?script=6&amp;deploy=1. TORQ'D stores them and does not call the RESTlet.</small>
      </div></div>
      <div className="setting-row"><div>
        <b>Test connection</b>
        <small>It runs only after Enabled is ticked and saved. Sign-in is reported on its own. Then one SuiteQL read runs (POST /services/rest/query/v1/suiteql, Prefer: transient, limit 1, offset 0, SELECT id FROM subsidiary). A 400 or a 403 after sign-in is shown as a permission problem, including a missing Subsidiaries view. While Enabled is off, nothing calls NetSuite.</small>
      </div></div>
      <div className="setting-row"><div>
        <b>OpenSSL, if you make the certificate yourself</b>
        <small>EC P-256: openssl req -new -x509 -newkey ec -pkeyopt ec_paramgen_curve:prime256v1 -pkeyopt ec_param_enc:named_curve -nodes -days 365 -out public.pem -keyout private.pem. EC P-521: openssl req -new -x509 -newkey ec -pkeyopt ec_paramgen_curve:secp521r1 -pkeyopt ec_param_enc:named_curve -nodes -days 365 -out public.pem -keyout private.pem. RSA-PSS: openssl req -new -x509 -newkey rsa:4096 -keyout private.pem -sigopt rsa_padding_mode:pss -sha256 -sigopt rsa_pss_saltlen:64 -out public.pem -nodes -days 365. Upload public.pem. Paste private.pem here.</small>
      </div></div>
    </details>
  );
}
