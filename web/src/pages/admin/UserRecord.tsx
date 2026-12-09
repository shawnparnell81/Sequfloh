import { useEffect, useState } from "react";
import { useNavigate, useParams } from "react-router-dom";
import { api, type RoleRec, type UserRec } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import { useTabTitle } from "../../lib/tabsContext";
import { RecordBar } from "../../components/RecordBar";
import { AdminFrame, fmtDate } from "./AdminFrame";
import { ChangeHistory } from "../../components/ChangeHistory";

type Form = { displayName: string; email: string; isActive: boolean; mustChangePassword: boolean; roleIds: string[]; password: string; siteId: string };
const blank: Form = { displayName: "", email: "", isActive: true, mustChangePassword: true, roleIds: [], password: "", siteId: "" };

export function UserRecord() {
  const { id = "new" } = useParams();
  const isNew = id === "new";
  const { can, refresh } = useAuth();
  const navigate = useNavigate();
  const [user, setUser] = useState<UserRec | null>(null);
  const [roles, setRoles] = useState<RoleRec[]>([]);
  const [editing, setEditing] = useState(isNew);
  const [form, setForm] = useState<Form>(blank);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState("");
  useTabTitle(isNew ? "New user" : user?.displayName);

  const [sites, setSites] = useState<{ id: string; name: string }[]>([]);
  const toForm = (u: UserRec): Form => ({ displayName: u.displayName, email: u.email, isActive: u.isActive, mustChangePassword: u.mustChangePassword, roleIds: u.roles.map((r) => r.id), password: "", siteId: u.siteId ?? "" });

  useEffect(() => {
    api<RoleRec[]>("/api/roles").then(setRoles).catch(() => undefined);
    api<{ id: string; name: string }[]>("/api/sites").then(setSites).catch(() => setSites([]));
    if (!isNew) api<UserRec>(`/api/users/${id}`).then((u) => { setUser(u); setForm(toForm(u)); }).catch((e) => setError(e.message));
  }, [id, isNew]);

  const save = async () => {
    setSaving(true);
    setError("");
    try {
      const body = { ...form, password: form.password || null, siteId: form.siteId || null };
      if (isNew) {
        const r = await api<{ id: string }>("/api/users", { method: "POST", body });
        navigate(`/admin/users/${r.id}`, { replace: true });
      } else {
        await api(`/api/users/${id}`, { method: "PUT", body });
        const u = await api<UserRec>(`/api/users/${id}`);
        setUser(u);
        setForm(toForm(u));
        setEditing(false);
        await refresh();
      }
    } catch (e) {
      setError((e as Error).message);
    } finally {
      setSaving(false);
    }
  };

  const cancel = () => {
    if (isNew || !editing) return navigate("/admin/users");
    if (user) setForm(toForm(user));
    setError("");
    setEditing(false);
  };

  const remove = async () => {
    try {
      await api(`/api/users/${id}`, { method: "DELETE" });
      navigate("/admin/users", { replace: true });
    } catch (e) {
      setError((e as Error).message);
    }
  };

  const toggleRole = (rid: string) =>
    setForm((f) => ({ ...f, roleIds: f.roleIds.includes(rid) ? f.roleIds.filter((x) => x !== rid) : [...f.roleIds, rid] }));

  if (!isNew && !user && !error) return <AdminFrame title="User"><></></AdminFrame>;

  return (
    <AdminFrame title={isNew ? "New user" : "User"}>
      <div className="record">
        <div className="record-head">
          <div>
            <div className="record-kind">User</div>
            <h2 className="record-title">{isNew ? "New user" : user?.displayName}</h2>
          </div>
          <RecordBar editing={editing} isNew={isNew} saving={saving} canEdit={can("users.manage")} canDelete={can("users.delete")}
            onEdit={() => setEditing(true)} onSave={save} onCancel={cancel} onDelete={remove} recordName={user?.displayName ?? "this user"} />
        </div>
        {error && <div className="error">{error}</div>}

        {editing ? (
          <div className="fields">
            <label>Name<input value={form.displayName} onChange={(e) => setForm({ ...form, displayName: e.target.value })} /></label>
            <label>Email<input type="email" value={form.email} onChange={(e) => setForm({ ...form, email: e.target.value })} /></label>
            <label>{isNew ? "Password (10+ characters)" : "New password (leave blank to keep)"}
              <input type="password" autoComplete="new-password" value={form.password} onChange={(e) => {
                const password = e.target.value;
                const must = password ? true : (isNew ? true : !!user?.mustChangePassword);
                setForm({ ...form, password, mustChangePassword: must });
              }} /></label>
            <label className="check"><input type="checkbox" checked={form.isActive} onChange={(e) => setForm({ ...form, isActive: e.target.checked })} /> Active (can sign in)</label>
            {user?.passwordChangeExempt || form.email.trim().toLowerCase() === "admin@torqd.com" || form.email.trim().toLowerCase() === "sparnell@dm-access.com"
              ? <p className="hint">This account is not required to change its password.</p>
              : <label className="check"><input type="checkbox" checked={form.mustChangePassword} onChange={(e) => setForm({ ...form, mustChangePassword: e.target.checked })} /> Must change password at next sign-in</label>}
            <label>Site <small>optional · does not limit access</small>
              <select value={form.siteId} onChange={(e) => setForm({ ...form, siteId: e.target.value })}>
                <option value="">No site</option>
                {sites.map((s) => <option key={s.id} value={s.id}>{s.name}</option>)}
              </select>
            </label>
            <fieldset>
              <legend>Roles</legend>
              {roles.map((r) => (
                <label key={r.id} className="check"><input type="checkbox" checked={form.roleIds.includes(r.id)} onChange={() => toggleRole(r.id)} /> {r.name}</label>
              ))}
            </fieldset>
          </div>
        ) : user && (
          <dl className="props">
            <dt>Name</dt><dd>{user.displayName}</dd>
            <dt>Email</dt><dd className="mono">{user.email}</dd>
            <dt>Status</dt><dd>{user.isActive ? <span className="state ok">Active</span> : <span className="state off">Inactive</span>}</dd>
            <dt>Password</dt><dd>{user.passwordChangeExempt ? "Not required to change" : user.mustChangePassword ? "Must change at next sign-in" : "No change required"}</dd>
            <dt>Site</dt><dd>{user.siteName ?? "—"}</dd>
            <dt>Roles</dt><dd>{user.roles.map((r) => <span key={r.id} className="chip">{r.name}</span>)}</dd>
            <dt>Added</dt><dd className="mono">{fmtDate(user.createdAt)}</dd>
            <dt>Last changed</dt><dd className="mono">{fmtDate(user.updatedAt)}</dd>
          </dl>
        )}
      </div>
      <ChangeHistory type="user" id={id} />
    </AdminFrame>
  );
}
