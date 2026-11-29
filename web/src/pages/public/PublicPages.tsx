import { useEffect, useState } from "react";
import { useNavigate, useParams } from "react-router-dom";
import { api, ApiError } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import { fmtDay, fmtDateTime } from "../../lib/dates";
import { fmtSize } from "../../lib/files";
import type { Report } from "../../lib/reports";
import { ReportDoc } from "../reports/ReportDoc";
import { Login } from "../Login";

function Brand() {
  return (
    <div className="gate-brand">
      <span className="stamp big">T</span>
      <h1 className="hero-title"><span>TORQ'D</span></h1>
      <p className="kicker">Quality · Engineering · Shop floor</p>
    </div>
  );
}

/** Opened from an invite link: the person picks their own password and is signed in with the roles Admin chose. */
export function InvitePage() {
  const { token } = useParams();
  const { refresh } = useAuth();
  const navigate = useNavigate();
  const [inv, setInv] = useState<{ displayName: string; email: string; expiresAt: string } | null>(null);
  const [error, setError] = useState("");
  const [password, setPassword] = useState("");
  const [again, setAgain] = useState("");
  const [busy, setBusy] = useState(false);
  useEffect(() => { api<typeof inv>(`/api/invites/${token}`).then(setInv).catch((e) => setError(e.message)); }, [token]);
  const accept = async () => {
    if (password !== again) { setError("The two passwords don't match."); return; }
    setBusy(true);
    try { await api(`/api/invites/${token}/accept`, { method: "POST", body: { password } }); await refresh(); navigate("/", { replace: true }); }
    catch (e) { setError((e as Error).message); }
    setBusy(false);
  };
  return (
    <div className="gate">
      <div className="hazard" aria-hidden />
      <Brand />
      <div className="gate-card" onKeyDown={(e) => e.key === "Enter" && inv && accept()}>
        <h2>{inv ? `Welcome, ${inv.displayName}` : "Invite"}</h2>
        {error && <div className="error">{error}</div>}
        {inv && <>
          <p>You're invited to TORQ'D as <b className="mono">{inv.email}</b>. Choose your password to finish. This link works until {fmtDateTime(inv.expiresAt)}.</p>
          <label>Password<input type="password" autoComplete="new-password" autoFocus value={password} onChange={(e) => setPassword(e.target.value)} /></label>
          <label>Password again<input type="password" autoComplete="new-password" value={again} onChange={(e) => setAgain(e.target.value)} /></label>
          <button className="btn primary" disabled={busy || !password} onClick={accept}>{busy ? "Setting up…" : "Set password and sign in"}</button>
        </>}
        {!inv && !error && <p>Opening…</p>}
      </div>
    </div>
  );
}

type Shared = { kind: "file" | "report"; expiresAt: string; note: string | null; sharedBy: string | null; file?: { name: string; size: number; currentVersion: number; updatedAt: string }; report?: Report };

/** Opened from a share link: one file to download, or one report to read, print or download. Nothing can be changed. */
export function SharePage() {
  const { token } = useParams();
  const { state } = useAuth();
  const [s, setS] = useState<Shared | null>(null);
  const [error, setError] = useState<{ status: number; message: string } | null>(null);
  useEffect(() => {
    setError(null);
    api<Shared>(`/api/share/${token}`).then((x) => { setS(x); document.title = x.file?.name ?? (x.report ? `${x.report.kindLabel} ${x.report.seq} - ${x.report.title}` : "TORQ'D"); })
      .catch((e: ApiError) => setError({ status: e.status, message: e.message }));
  }, [token, state.status]);
  if (error?.status === 401 && state.status !== "signedIn") return <Login />;
  if (error || !s) {
    return (
      <div className="gate"><div className="hazard" aria-hidden /><Brand />
        <div className="gate-card"><h2>Shared link</h2><p>{error ? (error.status === 404 ? "This link isn't valid any more. It may have expired or been turned off. Ask the person who sent it for a new one." : error.message) : "Opening…"}</p></div>
      </div>
    );
  }
  const dl = `/api/share/${token}/download`;
  const by = <span>Shared by {s.sharedBy ?? "TORQ'D"} · link works until {fmtDateTime(s.expiresAt)}{s.note && <> · <i>{s.note}</i></>}</span>;
  if (s.kind === "file" && s.file) {
    return (
      <div className="gate"><div className="hazard" aria-hidden /><Brand />
        <div className="gate-card share-card">
          <h2>Shared file</h2>
          <div className="file-name mono b">{s.file.name}</div>
          <dl className="props"><dt>Version</dt><dd className="mono">{s.file.currentVersion}</dd><dt>Size</dt><dd className="mono">{fmtSize(s.file.size)}</dd><dt>Last change</dt><dd>{fmtDay(s.file.updatedAt)}</dd></dl>
          <a className="btn primary" href={dl}>Download</a>
          <small>{by}</small>
        </div>
      </div>
    );
  }
  return (
    <div className="cb-print">
      <div className="cb-print-bar share-bar no-print"><b>{s.report!.kindLabel} {s.report!.seq}</b>{by}
        <button className="btn primary" onClick={() => window.print()}>Print / Save as PDF</button>
        <a className="btn ghost" href={`${dl}?format=xlsx`}>Excel</a><a className="btn ghost" href={`${dl}?format=csv`}>CSV</a></div>
      <div className="cb-paper wide"><ReportDoc r={s.report!} /></div>
    </div>
  );
}
