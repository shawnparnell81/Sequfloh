import { useCallback, useEffect, useState } from "react";
import { api } from "../lib/api";
import { useAuth } from "../lib/auth";
import { useApprovalOn, type ApprovalStatus } from "../lib/approval";
import { fmtDate } from "../pages/admin/AdminFrame";

/** Shown only when Admin has turned approval on for this area. When off, renders nothing. */
export function EditApproval({ area, fileId, subjectType, subjectId, version, name }: {
  area: string; fileId?: string; subjectType?: string; subjectId?: string; version?: number; name?: string;
}) {
  const on = useApprovalOn(area);
  const { can } = useAuth();
  const [info, setInfo] = useState<ApprovalStatus | null>(null);
  const [error, setError] = useState("");
  const load = useCallback(() => {
    if (!on) return Promise.resolve();
    const req = fileId
      ? api<ApprovalStatus>(`/api/eng/docs/approval/file/${fileId}`)
      : api<ApprovalStatus>(`/api/eng/docs/approval/subject?area=${encodeURIComponent(area)}&subjectType=${encodeURIComponent(subjectType!)}&subjectId=${subjectId}&version=${version}`);
    return req.then((r) => { setInfo(r); setError(""); }).catch((e) => setError(e.message));
  }, [on, area, fileId, subjectType, subjectId, version]);
  useEffect(() => { setInfo(null); load(); }, [load]);
  if (!on || !info?.required || !info.status) return null;
  const pending = info.status === "pending";
  const approve = async () => {
    try {
      const r = fileId
        ? await api<ApprovalStatus>(`/api/eng/docs/approval/file/${fileId}/approve`, { method: "POST" })
        : await api<ApprovalStatus>("/api/eng/docs/approval/approve", { method: "POST", body: { area, subjectType, subjectId, version } });
      setInfo(r); setError("");
    } catch (e) { setError((e as Error).message); }
  };
  return (
    <div className="edit-approval no-print">
      {pending
        ? <span className="stat t-warn">Pending approval</span>
        : <span className="stat t-ok">Approved{info.approvedByName && ` · ${info.approvedByName}`}{info.approvedAt && ` · ${fmtDate(info.approvedAt)}`}</span>}
      {pending && can("docs.approve") && <button type="button" className="btn" onClick={approve}>Approve{name ? ` ${name}` : ""}</button>}
      {error && <span className="error">{error}</span>}
    </div>
  );
}
