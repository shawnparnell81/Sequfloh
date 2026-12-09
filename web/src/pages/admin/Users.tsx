import { useCallback, useEffect, useState } from "react";
import { Link, useNavigate } from "react-router-dom";
import { api, type RoleRec, type UserRec } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import { fmtDateTime } from "../../lib/dates";
import { PrintButton } from "../../components/RecordBar";
import { Modal } from "../../components/Modal";
import { CopyLink } from "../../components/ShareDialog";
import { AdminFrame } from "./AdminFrame";

type Invite = { id: string; email: string; displayName: string; expiresAt: string; createdAt: string; createdByName: string | null; emailedAt: string | null; acceptedAt: string | null; revokedAt: string | null; status: string };
type InviteResult = { invite: Invite; link: string; emailed: boolean; emailConfigured: boolean; emailError: string | null };

export function Users() {
  const { can } = useAuth();
  const navigate = useNavigate();
  const [rows, setRows] = useState<UserRec[] | null>(null);
  const [invites, setInvites] = useState<Invite[]>([]);
  const [inviting, setInviting] = useState(false);
  const [sent, setSent] = useState<InviteResult | null>(null);
  const [error, setError] = useState("");
  const manage = can("users.manage");
  const load = useCallback(() => {
    api<UserRec[]>("/api/users").then(setRows).catch((e) => setError(e.message));
    if (manage) api<Invite[]>("/api/users/invites").then(setInvites).catch(() => undefined);
  }, [manage]);
  useEffect(() => { load(); }, [load]);
  const act = async (fn: () => Promise<unknown>) => { try { await fn(); setError(""); load(); } catch (e) { setError((e as Error).message); } };
  const waiting = invites.filter((i) => i.status !== "Accepted");

  return (
    <AdminFrame title="Users" actions={manage && <>
      <button className="btn" onClick={() => setInviting(true)}>Invite by email</button>
      <button className="btn primary" onClick={() => navigate("/admin/users/new")}>+ Add user</button>
    </>}>
      {error && <div className="error">{error}</div>}
      {rows && rows.length > 0 && (
        <>
          <div className="list-tools"><span className="count">{rows.length} {rows.length === 1 ? "user" : "users"}</span><PrintButton /></div>
          <table className="grid-table">
            <thead><tr><th>Name</th><th>Email</th><th>Site</th><th>Roles</th><th>Status</th></tr></thead>
            <tbody>
              {rows.map((u) => (
                <tr key={u.id} onClick={() => navigate(`/admin/users/${u.id}`)}>
                  <td className="strong"><Link to={`/admin/users/${u.id}`}>{u.displayName}</Link></td>
                  <td className="mono">{u.email}</td>
                  <td>{u.siteName ?? "—"}</td>
                  <td>{u.roles.map((r) => <span key={r.id} className="chip">{r.name}</span>)}</td>
                  <td>{u.isActive ? <span className="state ok">Active</span> : <span className="state off">Inactive</span>}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </>
      )}
      {manage && waiting.length > 0 && (
        <>
          <div className="section-label">Invites</div>
          <table className="grid-table">
            <thead><tr><th>Name</th><th>Email</th><th>Sent</th><th>Link works until</th><th>Status</th><th /></tr></thead>
            <tbody>{waiting.map((i) => (
              <tr key={i.id} className="static">
                <td className="strong">{i.displayName}</td><td className="mono">{i.email}</td>
                <td className="small">{fmtDateTime(i.createdAt)}{i.createdByName && ` · ${i.createdByName}`}<br />{i.emailedAt ? "Emailed" : "Link to copy"}</td>
                <td className="small">{fmtDateTime(i.expiresAt)}</td>
                <td><span className={`ready-tag ${i.status === "Waiting" ? "ok" : "todo"}`}>{i.status}</span></td>
                <td className="nowrap">
                  <button className="btn ghost" onClick={() => act(async () => setSent(await api<InviteResult>(`/api/users/invites/${i.id}/resend`, { method: "POST" })))}>New link</button>
                  {i.status === "Waiting" && <button className="btn ghost danger-text" onClick={() => act(() => api(`/api/users/invites/${i.id}`, { method: "DELETE" }))}>Turn off</button>}
                </td>
              </tr>))}</tbody>
          </table>
        </>
      )}
      {inviting && <InviteDialog onClose={() => setInviting(false)} onSent={(r) => { setInviting(false); setSent(r); load(); }} />}
      {sent && <InviteSent r={sent} onClose={() => setSent(null)} />}
    </AdminFrame>
  );
}

function InviteDialog({ onClose, onSent }: { onClose: () => void; onSent: (r: InviteResult) => void }) {
  const [roles, setRoles] = useState<RoleRec[]>([]);
  const [f, setF] = useState({ displayName: "", email: "", days: "7", roleIds: [] as string[] });
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  useEffect(() => { api<RoleRec[]>("/api/roles").then(setRoles).catch(() => undefined); }, []);
  const send = async () => {
    setBusy(true);
    try { onSent(await api<InviteResult>("/api/users/invites", { method: "POST", body: { displayName: f.displayName, email: f.email, roleIds: f.roleIds, days: Number(f.days) } })); }
    catch (e) { setError((e as Error).message); }
    setBusy(false);
  };
  return (
    <Modal title="Invite by email" onClose={onClose}
      actions={<button className="rb primary" disabled={busy || !f.displayName.trim() || !f.email.trim()} onClick={send}>{busy ? "Inviting…" : "Invite"}</button>}>
      {error && <div className="error">{error}</div>}
      <div className="fields two">
        <label>Name<input value={f.displayName} onChange={(e) => setF({ ...f, displayName: e.target.value })} autoFocus /></label>
        <label>Email<input type="email" value={f.email} onChange={(e) => setF({ ...f, email: e.target.value })} /></label>
        <label>Link works for<select value={f.days} onChange={(e) => setF({ ...f, days: e.target.value })}>{[1, 3, 7, 14, 30].map((d) => <option key={d} value={d}>{d} day{d > 1 ? "s" : ""}</option>)}</select></label>
      </div>
      <div className="section-label">Roles</div>
      <div className="sec-ticks">{roles.map((r) => (
        <label key={r.id} className="inline-check"><input type="checkbox" checked={f.roleIds.includes(r.id)} onChange={(e) => setF({ ...f, roleIds: e.target.checked ? [...f.roleIds, r.id] : f.roleIds.filter((x) => x !== r.id) })} />{r.name}</label>
      ))}</div>
      <p className="hint">They open the link, choose their own password and are signed in with these roles. The link works once.</p>
    </Modal>
  );
}

function InviteSent({ r, onClose }: { r: InviteResult; onClose: () => void }) {
  return (
    <Modal title={`Invite for ${r.invite.displayName}`} onClose={onClose}>
      {r.emailed ? <div className="callout ok">Emailed to <b className="mono">{r.invite.email}</b>. You can also copy the link below.</div>
        : r.emailError ? <div className="callout warn">{r.emailError}</div>
        : <div className="callout warn">Email isn't set up, so nothing was sent. Copy the link and send it to <b className="mono">{r.invite.email}</b> any way you like.</div>}
      <CopyLink link={r.link} label="Invite link" />
      <p className="hint">Shown once. It works until {fmtDateTime(r.invite.expiresAt)}, one time only. Use New link if it's lost.</p>
    </Modal>
  );
}
