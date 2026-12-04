import { useState } from "react";
import { api } from "../lib/api";
import { useAuth } from "../lib/auth";
import { logoUrl, useCompany } from "../lib/company";

export function ChangePassword() {
  const { refresh, signOut } = useAuth();
  const company = useCompany();
  const logo = logoUrl(company);
  const [currentPassword, setCurrentPassword] = useState("");
  const [newPassword, setNewPassword] = useState("");
  const [confirm, setConfirm] = useState("");
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);

  const submit = async () => {
    if (newPassword !== confirm) {
      setError("The new password and the confirmation don't match.");
      return;
    }
    setBusy(true);
    setError("");
    try {
      await api("/api/auth/change-password", { method: "POST", body: { currentPassword, newPassword } });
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
        {logo ? <img className="company-logo big" src={logo} alt={company.name ?? "Company logo"} /> : <span className="stamp big">T</span>}
        <h1 className="hero-title"><span>TORQ'D</span></h1>
        {company.name && <p className="gate-company">{company.name}</p>}
        <p className="kicker">Quality · Engineering · Shop floor</p>
      </div>
      <div className="gate-card" onKeyDown={(e) => e.key === "Enter" && submit()}>
        <h2>Change your password</h2>
        <p>You need to set a new password before you can continue.</p>
        <label>Current password<input type="password" autoComplete="current-password" autoFocus value={currentPassword} onChange={(e) => setCurrentPassword(e.target.value)} /></label>
        <label>New password <small>(10+ characters)</small><input type="password" autoComplete="new-password" value={newPassword} onChange={(e) => setNewPassword(e.target.value)} /></label>
        <label>Confirm new password<input type="password" autoComplete="new-password" value={confirm} onChange={(e) => setConfirm(e.target.value)} /></label>
        {error && <div className="error">{error}</div>}
        <button className="btn primary wide" onClick={submit} disabled={busy}>{busy ? "Saving…" : "Save new password"}</button>
        <button className="btn wide" onClick={() => signOut()} disabled={busy}>Sign out</button>
      </div>
    </div>
  );
}
