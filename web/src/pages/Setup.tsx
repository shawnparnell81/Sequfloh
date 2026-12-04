import { useState, type ChangeEvent } from "react";
import { api } from "../lib/api";
import { useAuth } from "../lib/auth";
import { markSessionOpen } from "../lib/sessionOpen";

/** First run only. The first account gets every permission through a role you name here; Admin can change it later. */
export function Setup() {
  const { refresh } = useAuth();
  const [f, setF] = useState({ displayName: "", email: "", password: "", roleName: "" });
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  const set = (k: keyof typeof f) => (e: ChangeEvent<HTMLInputElement>) => setF({ ...f, [k]: e.target.value });

  const submit = async () => {
    setBusy(true);
    setError("");
    try {
      await api("/api/setup", { method: "POST", body: f });
      markSessionOpen();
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
        <h1 className="hero-title"><span>First</span><span className="outline"> run</span></h1>
        <p className="kicker">Create the first account</p>
      </div>
      <div className="gate-card" onKeyDown={(e) => e.key === "Enter" && submit()}>
        <h2>Set up TORQ'D</h2>
        <label>Your name<input value={f.displayName} onChange={set("displayName")} /></label>
        <label>Email<input type="email" value={f.email} onChange={set("email")} /></label>
        <label>Password <small>(10+ characters)</small><input type="password" autoComplete="new-password" value={f.password} onChange={set("password")} /></label>
        <label>Name your role <small>(it gets every permission; you can change it later)</small><input value={f.roleName} onChange={set("roleName")} /></label>
        {error && <div className="error">{error}</div>}
        <button className="btn primary wide" onClick={submit} disabled={busy}>{busy ? "Creating…" : "Create account"}</button>
      </div>
    </div>
  );
}
