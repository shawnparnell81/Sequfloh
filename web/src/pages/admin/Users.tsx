import { useEffect, useState } from "react";
import { Link, useNavigate } from "react-router-dom";
import { api, type UserRec } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import { PrintButton } from "../../components/RecordBar";
import { AdminFrame } from "./AdminFrame";

export function Users() {
  const { can } = useAuth();
  const navigate = useNavigate();
  const [rows, setRows] = useState<UserRec[] | null>(null);
  const [error, setError] = useState("");
  useEffect(() => { api<UserRec[]>("/api/users").then(setRows).catch((e) => setError(e.message)); }, []);

  return (
    <AdminFrame title="Users" actions={can("users.manage") && <button className="btn primary" onClick={() => navigate("/admin/users/new")}>+ Add user</button>}>
      {error && <div className="error">{error}</div>}
      {rows && rows.length > 0 && (
        <>
          <div className="list-tools"><span className="count">{rows.length} {rows.length === 1 ? "user" : "users"}</span><PrintButton /></div>
          <table className="grid-table">
            <thead><tr><th>Name</th><th>Email</th><th>Roles</th><th>Status</th></tr></thead>
            <tbody>
              {rows.map((u) => (
                <tr key={u.id} onClick={() => navigate(`/admin/users/${u.id}`)}>
                  <td className="strong"><Link to={`/admin/users/${u.id}`}>{u.displayName}</Link></td>
                  <td className="mono">{u.email}</td>
                  <td>{u.roles.map((r) => <span key={r.id} className="chip">{r.name}</span>)}</td>
                  <td>{u.isActive ? <span className="state ok">Active</span> : <span className="state off">Inactive</span>}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </>
      )}
    </AdminFrame>
  );
}
