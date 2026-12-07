import { useState } from "react";
import { api, ApiError } from "../../lib/api";
import { useAuth } from "../../lib/auth";
import { fileStem, withTypedName } from "../../lib/forms";
import { saveToComputer } from "../../lib/save";
import { FolderPicker } from "../../components/FolderPicker";
import { Modal } from "../../components/Modal";

type Props = { filledId: string; fileName: string; workOrderNumber?: string | null; onSaved?: (msg: string) => void; className?: string };

/**
 * Where a completed form goes: into a Files folder the person picks (the work order keeps its own copy and link),
 * and/or onto their computer through the computer's own Save dialog, always under the exact file name.
 */
export function SaveCompleted({ filledId, fileName, workOrderNumber, onSaved, className = "btn" }: Props) {
  const { can } = useAuth();
  const [picking, setPicking] = useState(false);
  const [naming, setNaming] = useState<"files" | "computer" | null>(null);
  const [name, setName] = useState(fileStem(fileName));
  const [clash, setClash] = useState<{ folderId: string | null; path: string; name: string } | null>(null);
  const [msg, setMsg] = useState("");
  const [error, setError] = useState("");
  const done = (m: string) => { setMsg(m); onSaved?.(m); };
  const resolved = () => withTypedName(fileName, name);
  const start = (kind: "files" | "computer") => { setName(fileStem(fileName)); setError(""); setMsg(""); setNaming(kind); };
  const save = async (folderId: string | null, path: string, asNewVersion = false, chosen?: string) => {
    const check = withTypedName(fileName, chosen ?? name);
    if (check.error) { setError(check.error); return; }
    try {
      const r = await api<{ version: number; outcome: string; fileName?: string }>(`/api/forms/filled/${filledId}/save-to-files`, { method: "POST", body: { folderId, asNewVersion, fileName: name.trim() || null } });
      setPicking(false); setClash(null); setNaming(null);
      const used = r.fileName ?? check.name;
      done(`Saved to ${path} as ${used}${r.outcome === "versioned" ? ` (version ${r.version})` : ""}.${workOrderNumber ? ` ${workOrderNumber} keeps its link.` : ""}`);
    } catch (e) {
      if (e instanceof ApiError && e.status === 409 && /already in that folder/.test(e.message)) { setPicking(false); setNaming(null); setClash({ folderId, path, name: check.name }); }
      else setError((e as Error).message);
    }
  };
  const toComputer = async () => {
    const check = resolved();
    if (check.error) { setError(check.error); return; }
    try {
      const r = await saveToComputer(`/api/forms/filled/${filledId}/content`, check.name);
      setNaming(null);
      if (r === "saved") done(`Saved ${check.name} to your computer.`);
      if (r === "downloaded") done(`Downloading ${check.name}. Your browser's download setting decides where it goes.`);
    } catch (e) { setError((e as Error).message); }
  };
  const ext = fileName.includes(".") ? "." + fileName.split(".").pop() : "";
  const nameBox = (
    <label>File name <small>Type any name, for example WO-VAL-2026-001 or TRP-2026-001. The {ext || "original"} extension is kept.</small>
      <input className="mono" value={name} onChange={(e) => setName(e.target.value)} autoFocus /></label>
  );
  return (
    <>
      {can("files.upload") && <button className={className} onClick={() => start("files")}>Save to Files…</button>}
      <button className={className} onClick={() => start("computer")}>Save to my computer</button>
      {msg && <span className="save-note">{msg}</span>}
      {naming === "files" && <Modal title="Save to Files" onClose={() => setNaming(null)}
        actions={<button className="rb primary" onClick={() => { const check = resolved(); if (check.error) setError(check.error); else { setError(""); setNaming(null); setPicking(true); } }}>Pick a folder</button>}>
        {error && <div className="error">{error}</div>}
        <div className="fields">{nameBox}</div>
      </Modal>}
      {naming === "computer" && <Modal title="Save to my computer" onClose={() => setNaming(null)}
        actions={<button className="rb primary" onClick={toComputer}>Save</button>}>
        {error && <div className="error">{error}</div>}
        <div className="fields">{nameBox}</div>
      </Modal>}
      {picking && <FolderPicker title={`Save ${resolved().name} to Files`} button="Save here" onClose={() => { setPicking(false); setNaming("files"); }}
        note={`${workOrderNumber ? `${workOrderNumber} keeps its own copy and link. ` : ""}If that name is already in the folder, you can save it as a new version or pick another folder.`}
        onPick={(id, path) => save(id, path)} />}
      {clash && (
        <Modal title={`${clash.name} is already in that folder`} onClose={() => setClash(null)}
          actions={<>
            <button className="rb" onClick={() => { setClash(null); setPicking(true); }}>Pick another folder</button>
            <button className="rb primary" onClick={() => save(clash.folderId, clash.path, true, fileStem(clash.name))}>Save as a new version of it</button>
          </>}>
          <p>{clash.path} already has a file named {clash.name}. Names are never changed, so save it as that file's next version or pick another folder.</p>
        </Modal>
      )}
    </>
  );
}
