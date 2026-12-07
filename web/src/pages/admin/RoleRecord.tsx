import { useEffect, useMemo, useState } from "react";
import { useNavigate, useParams } from "react-router-dom";
import { api, type PermissionDef, type RoleRec } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import { useTabTitle } from "../../lib/tabsContext";
import { RecordBar } from "../../components/RecordBar";
import { AdminFrame, fmtDate } from "./AdminFrame";
import { CopyRoleDialog } from "./CopyRoleDialog";
import { ChangeHistory } from "../../components/ChangeHistory";

type Form = { name: string; description: string; permissions: string[]; timeManagedRoleIds: string[] };

export function RoleRecord() {
  const { id = "new" } = useParams();
  const isNew = id === "new";
  const { can, refresh } = useAuth();
  const navigate = useNavigate();
  const [role, setRole] = useState<RoleRec | null>(null);
  const [roles, setRoles] = useState<RoleRec[]>([]);
  const [catalog, setCatalog] = useState<PermissionDef[]>([]);
  const [editing, setEditing] = useState(isNew);
  const [form, setForm] = useState<Form>({ name: "", description: "", permissions: [], timeManagedRoleIds: [] });
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState("");
  const [copying, setCopying] = useState(false);
  useTabTitle(isNew ? "New role" : role?.name);

  const toForm = (r: RoleRec): Form => ({ name: r.name, description: r.description ?? "", permissions: r.permissions, timeManagedRoleIds: r.timeManagedRoleIds ?? [] });
  const groups = useMemo(() => [...new Set(catalog.map((p) => p.group))], [catalog]);

  useEffect(() => {
    api<PermissionDef[]>("/api/permissions").then(setCatalog).catch(() => undefined);
    api<RoleRec[]>("/api/roles").then(setRoles).catch(() => undefined);
    if (!isNew) api<RoleRec>(`/api/roles/${id}`).then((r) => { setRole(r); setForm(toForm(r)); }).catch((e) => setError(e.message));
  }, [id, isNew]);

  const save = async () => {
    setSaving(true);
    setError("");
    try {
      if (isNew) {
        const r = await api<{ id: string }>("/api/roles", { method: "POST", body: form });
        navigate(`/admin/roles/${r.id}`, { replace: true });
      } else {
        await api(`/api/roles/${id}`, { method: "PUT", body: form });
        const r = await api<RoleRec>(`/api/roles/${id}`);
        setRole(r);
        setForm(toForm(r));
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
    if (isNew || !editing) return navigate("/admin/roles");
    if (role) setForm(toForm(role));
    setError("");
    setEditing(false);
  };

  const remove = async () => {
    try {
      await api(`/api/roles/${id}`, { method: "DELETE" });
      navigate("/admin/roles", { replace: true });
    } catch (e) {
      setError((e as Error).message);
    }
  };

  const toggle = (key: string) =>
    setForm((f) => ({ ...f, permissions: f.permissions.includes(key) ? f.permissions.filter((k) => k !== key) : [...f.permissions, key] }));

  const toggleGroup = (group: string, on: boolean) => {
    const keys = catalog.filter((p) => p.group === group).map((p) => p.key);
    setForm((f) => {
      if (on) {
        const add = keys.filter((k) => !f.permissions.includes(k));
        return add.length ? { ...f, permissions: [...f.permissions, ...add] } : f;
      }
      return { ...f, permissions: f.permissions.filter((k) => !keys.includes(k)) };
    });
  };

  const toggleTimeRole = (roleId: string) =>
    setForm((f) => ({ ...f, timeManagedRoleIds: f.timeManagedRoleIds.includes(roleId) ? f.timeManagedRoleIds.filter((k) => k !== roleId) : [...f.timeManagedRoleIds, roleId] }));

  if (!isNew && !role && !error) return <AdminFrame title="Role"><></></AdminFrame>;

  return (
    <AdminFrame title={isNew ? "New role" : "Role"}>
      <div className="record">
        <div className="record-head">
          <div>
            <div className="record-kind">Role</div>
            <h2 className="record-title">{isNew ? "New role" : role?.name}</h2>
          </div>
          <div className="record-actions">
            {!isNew && can("roles.manage") && <button type="button" className="btn" onClick={() => setCopying(true)}>Copy</button>}
            <RecordBar editing={editing} isNew={isNew} saving={saving} canEdit={can("roles.manage")} canDelete={can("roles.manage")}
              onEdit={() => setEditing(true)} onSave={save} onCancel={cancel} onDelete={remove} recordName={role?.name ?? "this role"} />
          </div>
        </div>
        {error && <div className="error">{error}</div>}

        {editing ? (
          <div className="fields">
            <label>Role name<input value={form.name} onChange={(e) => setForm({ ...form, name: e.target.value })} /></label>
            <label>Description<input value={form.description} onChange={(e) => setForm({ ...form, description: e.target.value })} /></label>
          </div>
        ) : role && (
          <dl className="props">
            <dt>Role name</dt><dd>{role.name}</dd>
            {role.description && <><dt>Description</dt><dd>{role.description}</dd></>}
            <dt>Users</dt><dd className="mono">{role.userCount}</dd>
            <dt>Last changed</dt><dd className="mono">{fmtDate(role.updatedAt)}</dd>
          </dl>
        )}

        <h3 className="section-label">What this role can do</h3>
        <div className="perm-groups">
          {groups.map((g) => {
            const items = catalog.filter((p) => p.group === g);
            const keys = items.map((p) => p.key);
            const onCount = keys.filter((k) => form.permissions.includes(k)).length;
            const allOn = keys.length > 0 && onCount === keys.length;
            const someOn = onCount > 0 && !allOn;
            return (
            <div key={g} className="perm-group">
              <div className="perm-group-head">
                <div className="perm-group-name">{g}</div>
                <label className={`perm-tick-all ${editing ? "" : "readonly"}`}>
                  <input type="checkbox" checked={allOn} disabled={!editing}
                    ref={(el) => { if (el) el.indeterminate = someOn; }}
                    onChange={() => toggleGroup(g, !allOn)} />
                  Tick all
                </label>
              </div>
              {items.map((p) => {
                const on = form.permissions.includes(p.key);
                return (
                  <label key={p.key} className={`perm ${on ? "on" : ""} ${editing ? "" : "readonly"}`}>
                    <input type="checkbox" checked={on} disabled={!editing} onChange={() => toggle(p.key)} />
                    <span className="perm-text"><b>{p.label}</b><small>{p.description}</small></span>
                  </label>
                );
              })}
            </div>
            );
          })}
        </div>

        <h3 className="section-label">Can see and manage time for these roles</h3>
        <p className="muted section-help">People with Manage everyone's time already see and manage all time. Tick the roles this role should see and manage time for.</p>
        <div className="perm-groups">
          <div className="perm-group">
            {roles.filter((r) => r.id !== role?.id).map((r) => {
              const on = form.timeManagedRoleIds.includes(r.id);
              return (
                <label key={r.id} className={`perm ${on ? "on" : ""} ${editing ? "" : "readonly"}`}>
                  <input type="checkbox" checked={on} disabled={!editing} onChange={() => toggleTimeRole(r.id)} />
                  <span className="perm-text"><b>{r.name}</b></span>
                </label>
              );
            })}
            {roles.filter((r) => r.id !== role?.id).length === 0 && <p className="muted">Add other roles first, then come back and tick the ones this role can manage time for.</p>}
          </div>
        </div>
      </div>
      {copying && role && <CopyRoleDialog source={role} onClose={() => setCopying(false)} onCopied={(id) => navigate(`/admin/roles/${id}`)} />}
      <ChangeHistory type="role" id={id} />
    </AdminFrame>
  );
}
