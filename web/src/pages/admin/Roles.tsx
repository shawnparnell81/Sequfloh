import { useEffect, useState } from "react";
import { Link, useNavigate } from "react-router-dom";
import { api, type RoleRec } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import { PrintButton } from "../../components/RecordBar";
import { AdminFrame } from "./AdminFrame";
import { CopyRoleDialog } from "./CopyRoleDialog";

export function Roles() {
  const navigate = useNavigate();
  const { can } = useAuth();
  const [rows, setRows] = useState<RoleRec[] | null>(null);
  const [error, setError] = useState("");
  const [copying, setCopying] = useState<RoleRec | null>(null);
  useEffect(() => { api<RoleRec[]>("/api/roles").then(setRows).catch((e) => setError(e.message)); }, []);

  return (
    <AdminFrame title="Roles" actions={<button className="btn primary" onClick={() => navigate("/admin/roles/new")}>+ Add role</button>}>
      {error && <div className="error">{error}</div>}
      {rows && rows.length > 0 && (
        <>
          <div className="list-tools"><span className="count">{rows.length} {rows.length === 1 ? "role" : "roles"}</span><PrintButton /></div>
          <table className="grid-table">
            <thead><tr><th>Role</th><th>Description</th><th className="num">Permissions</th><th className="num">Users</th>{can("roles.manage") && <th className="no-print"></th>}</tr></thead>
            <tbody>
              {rows.map((r) => (
                <tr key={r.id} onClick={() => navigate(`/admin/roles/${r.id}`)}>
                  <td className="strong"><Link to={`/admin/roles/${r.id}`}>{r.name}</Link></td>
                  <td>{r.description}</td>
                  <td className="num mono">{r.permissions.length}</td>
                  <td className="num mono">{r.userCount}</td>
                  {can("roles.manage") && (
                    <td className="no-print" onClick={(e) => e.stopPropagation()}>
                      <button type="button" className="btn ghost" onClick={() => setCopying(r)}>Copy</button>
                    </td>
                  )}
                </tr>
              ))}
            </tbody>
          </table>
        </>
      )}
      {copying && <CopyRoleDialog source={copying} onClose={() => setCopying(null)} onCopied={(id) => navigate(`/admin/roles/${id}`)} />}
    </AdminFrame>
  );
}
