import { useEffect, useState } from "react";
import { api } from "../../lib/api";
import { FolderPicker } from "../../components/FolderPicker";
import { FilePicker } from "../../components/FilePicker";
import { forgetApprovalFlags, type ApprovalAreaFlag } from "../../lib/approval";
import { AdminFrame } from "./AdminFrame";

type Ref = { id: string; name: string; path: string } | null;
type Settings = { proceduresFolder: Ref; calibrationFile: Ref; masterDocumentsFile: Ref; approval: ApprovalAreaFlag[] };

export function DocumentSettings() {
  const [s, setS] = useState<Settings | null>(null);
  const [error, setError] = useState("");
  const [msg, setMsg] = useState("");
  const [pick, setPick] = useState<"folder" | "calibration" | "master" | null>(null);
  const load = () => api<Settings>("/api/admin/document-settings").then(setS).catch((e) => setError(e.message));
  useEffect(() => { load(); }, []);
  const savePointers = async (body: { proceduresFolderId?: string | null; calibrationFileId?: string | null; masterDocumentsFileId?: string | null }) => {
    try {
      await api("/api/admin/document-settings/pointers", { method: "PUT", body: {
        proceduresFolderId: body.proceduresFolderId !== undefined ? body.proceduresFolderId : s?.proceduresFolder?.id ?? null,
        calibrationFileId: body.calibrationFileId !== undefined ? body.calibrationFileId : s?.calibrationFile?.id ?? null,
        masterDocumentsFileId: body.masterDocumentsFileId !== undefined ? body.masterDocumentsFileId : s?.masterDocumentsFile?.id ?? null,
      } });
      setMsg("Saved."); setError(""); setPick(null); await load();
    } catch (e) { setError((e as Error).message); setMsg(""); }
  };
  const toggle = async (key: string, required: boolean) => {
    try {
      const r = await api<{ areas: ApprovalAreaFlag[] }>("/api/admin/document-settings/approval", { method: "PUT", body: { areas: { [key]: required } } });
      setS((cur) => cur && { ...cur, approval: r.areas }); forgetApprovalFlags(); setMsg("Saved."); setError("");
    } catch (e) { setError((e as Error).message); setMsg(""); }
  };
  return (
    <AdminFrame title="Document settings">
      {error && <div className="error">{error}</div>}
      {msg && <div className="save-note">{msg}</div>}
      <p className="muted">These tabs in Engineering open the same File Room folder or file. Changing a target here does not copy, rename or change the file.</p>
      <div className="setting-row">
        <div><b>Procedures folder</b><small>{s?.proceduresFolder ? s.proceduresFolder.path : "Not chosen yet."}</small></div>
        <button className="btn" onClick={() => setPick("folder")}>Choose folder</button>
      </div>
      <div className="setting-row">
        <div><b>Calibration file</b><small>{s?.calibrationFile ? s.calibrationFile.path : "Not chosen yet."}</small></div>
        <button className="btn" onClick={() => setPick("calibration")}>Choose file</button>
      </div>
      <div className="setting-row">
        <div><b>Master Documents file</b><small>{s?.masterDocumentsFile ? s.masterDocumentsFile.path : "Not chosen yet."}</small></div>
        <button className="btn" onClick={() => setPick("master")}>Choose file</button>
      </div>
      <h2 className="section-label">Approval of saved edits</h2>
      <p className="muted">Off unless you turn an area on. While off, people see no approval badges, buttons or statuses, and saving just saves. When an area is on, a person whose role has the “Approve saved edits” permission (granted in Admin · Roles) must approve a saved edit. Revisions are never changed automatically.</p>
      {s?.approval.map((a) => (
        <div className="setting-row" key={a.key}>
          <div><b>{a.label}</b><small>{a.required ? "On: a saved edit stays pending until it is approved." : "Off: nothing is shown to users."}</small></div>
          <button className={`btn${a.required ? " dark" : ""}`} onClick={() => toggle(a.key, !a.required)}>{a.required ? "Turn off" : "Turn on"}</button>
        </div>
      ))}
      {pick === "folder" && <FolderPicker title="Procedures folder" button="Use this folder" note="The Procedures tab will list the files in this folder." onClose={() => setPick(null)} onPick={(id) => savePointers({ proceduresFolderId: id })} />}
      {pick === "calibration" && <FilePicker title="Calibration file" button="Use this file" note="The Calibration tab will open this file in the document viewer." onClose={() => setPick(null)} onPick={(id) => savePointers({ calibrationFileId: id })} />}
      {pick === "master" && <FilePicker title="Master Documents file" button="Use this file" note="The Master Documents tab will open this file in the document viewer." onClose={() => setPick(null)} onPick={(id) => savePointers({ masterDocumentsFileId: id })} />}
    </AdminFrame>
  );
}
