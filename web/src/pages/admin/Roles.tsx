import { useEffect, useState } from "react";
import { Link, useNavigate } from "react-router-dom";
import { api, type RoleRec } from "../../lib/api";
import { PrintButton } from "../../components/RecordBar";
import { AdminFrame } from "./AdminFrame";

export function Roles() {
  const navigate = useNavigate();
  const [rows, setRows] = useState<RoleRec[] | null>(null);
  const [error, setError] = useState("");
  useEffect(() => { api<RoleRec[]>("/api/roles").then(setRows).catch((e) => setError(e.message)); }, []);

  return (
    <AdminFrame title="Roles" actions={<button className="btn primary" onClick={() => navigate("/admin/roles/new")}>+ Add role</button>}>
      {error && <div className="error">{error}</div>}
      {rows && rows.length > 0 && (
        <>
          <div className="list-tools"><span className="count">{rows.length} {rows.length === 1 ? "role" : "roles"}</span><PrintButton /></div>
          <table className="grid-table">
            <thead><tr><th>Role</th><th>Description</th><th className="num">Permissions</th><th className="num">Users</th></tr></thead>
            <tbody>
              {rows.map((r) => (
                <tr key={r.id} onClick={() => navigate(`/admin/roles/${r.id}`)}>
                  <td className="strong"><Link to={`/admin/roles/${r.id}`}>{r.name}</Link></td>
                  <td>{r.description}</td>
                  <td className="num mono">{r.permissions.length}</td>
                  <td className="num mono">{r.userCount}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </>
      )}
    </AdminFrame>
  );
}
