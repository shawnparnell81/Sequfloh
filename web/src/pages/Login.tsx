import { useState } from "react";
import { api } from "../lib/api";
import { useAuth } from "../lib/auth";
import { REMEMBER_EMAIL_KEY } from "../lib/tabs";

export function Login() {
  const { refresh } = useAuth();
  // "Remember me" keeps only the email in this browser. Signing in always lasts until the browser closes, never longer.
  const [email, setEmail] = useState(() => localStorage.getItem(REMEMBER_EMAIL_KEY) ?? "");
  const [remember, setRemember] = useState(() => !!localStorage.getItem(REMEMBER_EMAIL_KEY));
  const [password, setPassword] = useState("");
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);

  const submit = async () => {
    setBusy(true);
    setError("");
    try {
      await api("/api/auth/login", { method: "POST", body: { email, password } });
      if (remember) localStorage.setItem(REMEMBER_EMAIL_KEY, email.trim()); else localStorage.removeItem(REMEMBER_EMAIL_KEY);
      await refresh();
    } catch (e) {
      setError((e as Error).message);
    } finally {
      setBusy(false);
    }
  };

  return (
    <div className="gate">
      <div className="hazard" aria-hidden />
      <div className="gate-brand">
        <span className="stamp big">T</span>
        <h1 className="hero-title"><span>TORQ'D</span></h1>
        <p className="kicker">Quality · Engineering · Shop floor</p>
      </div>
      <div className="gate-card" onKeyDown={(e) => e.key === "Enter" && submit()}>
        <h2>Sign in</h2>
        <label>Email<input type="email" autoComplete="username" value={email} onChange={(e) => setEmail(e.target.value)} /></label>
        <label>Password<input type="password" autoFocus={!!email} autoComplete="current-password" value={password} onChange={(e) => setPassword(e.target.value)} /></label>
        <label className="remember"><input type="checkbox" checked={remember} onChange={(e) => setRemember(e.target.checked)} /> Remember me <small>remembers your email only; closing the browser signs you out</small></label>
        {error && <div className="error">{error}</div>}
        <button className="btn primary wide" onClick={submit} disabled={busy}>{busy ? "Signing in…" : "Sign in"}</button>
      </div>
    </div>
  );
}
