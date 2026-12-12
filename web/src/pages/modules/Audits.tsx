import { useCallback, useEffect, useState } from "react";
import { Link, useNavigate } from "react-router-dom";
import { api } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import { Hero } from "../../components/Hero";
import { Loading } from "../../components/Skeleton";

type AuditForm = { key: string; title: string; designId: string | null; documentId: string | null; rev: string | null; released: boolean };
type AuditRecord = { id: string; recordNo: string; status: string; reference: string | null; designId: string; title: string | null; documentId: string | null };
type Audits = { forms: AuditForm[]; records: AuditRecord[] };

/** Audit templates and the records filled from the ones that have been released. Document IDs are only the ones a person typed. */
export function AuditsHome() {
  const navigate = useNavigate();
  const { can } = useAuth();
  const [data, setData] = useState<Audits | null>(null);
  const [error, setError] = useState("");
  const [busy, setBusy] = useState("");
  const load = useCallback(() => api<Audits>("/api/audits").then(setData).catch((e) => setError(e.message)), []);
  useEffect(() => { load(); }, [load]);
  const fill = async (designId: string) => {
    setBusy(designId);
    try {
      const r = await api<{ id: string }>(`/api/forms/built/${designId}/entries`, { method: "POST", body: {} });
      navigate(`/forms/records/${r.id}`);
    } catch (e) { setError((e as Error).message); setBusy(""); }
  };
  return (
    <>
      <Hero compact title="Audits" kicker="Filled from the audit templates" />
      <section className="content">
        {error && <div className="error" onClick={() => setError("")}>{error}</div>}
        {!data && !error && <Loading label="Opening audits…" />}
        {data && (
          <>
            <table className="grid-table">
              <thead><tr><th>Form</th><th>Document ID</th><th>Rev</th><th></th></tr></thead>
              <tbody>{data.forms.map((f) => (
                <tr key={`${f.key}-${f.designId ?? "new"}`} className="static">
                  <td>{f.title}</td>
                  <td className="mono">{f.released ? (f.documentId ?? "—") : "Not released yet"}</td>
                  <td className="mono">{f.released ? (f.rev ?? "—") : "—"}</td>
                  <td className="no-print">
                    {f.released && f.designId && can("forms.fill") && <button type="button" className="btn" disabled={busy === f.designId} onClick={() => fill(f.designId!)}>Fill in</button>}
                    {!f.released && can("forms.manage") && (
                      <Link className="btn" to={f.designId ? `/forms/built/${f.designId}` : `/forms/built/library?template=${encodeURIComponent(f.key)}`}>
                        {f.designId ? "Release in the form builder" : "Start in the form builder"}
                      </Link>
                    )}
                  </td>
                </tr>
              ))}</tbody>
            </table>
            <div className="section-label">Filled audit records</div>
            {data.records.length === 0 ? <p className="muted">No audit records yet.</p> : (
              <table className="grid-table">
                <thead><tr><th>Record</th><th>Form</th><th>Document ID</th><th>Status</th></tr></thead>
                <tbody>{data.records.map((r) => (
                  <tr key={r.id} onClick={() => navigate(`/forms/records/${r.id}`)}>
                    <td className="mono strong">{r.recordNo}</td>
                    <td>{r.title ?? "—"}</td>
                    <td className="mono">{r.documentId ?? "—"}</td>
                    <td>{r.status}</td>
                  </tr>
                ))}</tbody>
              </table>
            )}
          </>
        )}
      </section>
    </>
  );
}
