import { useState } from "react";
import { api } from "../lib/api";
import { useAuth } from "../lib/auth";

export function Login() {
  const { refresh } = useAuth();
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);

  const submit = async () => {
    setBusy(true);
    setError("");
    try {
      await api("/api/auth/login", { method: "POST", body: { email, password } });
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
        <label>Password<input type="password" autoComplete="current-password" value={password} onChange={(e) => setPassword(e.target.value)} /></label>
        {error && <div className="error">{error}</div>}
        <button className="btn primary wide" onClick={submit} disabled={busy}>{busy ? "Signing in…" : "Sign in"}</button>
      </div>
    </div>
  );
}
