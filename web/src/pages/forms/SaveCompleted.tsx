import { useState } from "react";
import { api, ApiError } from "../../lib/api";
import { useAuth } from "../../lib/auth";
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
  const [clash, setClash] = useState<{ folderId: string | null; path: string } | null>(null);
  const [msg, setMsg] = useState("");
  const done = (m: string) => { setMsg(m); onSaved?.(m); };
  const save = async (folderId: string | null, path: string, asNewVersion = false) => {
    try {
      const r = await api<{ version: number; outcome: string }>(`/api/forms/filled/${filledId}/save-to-files`, { method: "POST", body: { folderId, asNewVersion } });
      setPicking(false); setClash(null);
      done(`Saved to ${path} as ${fileName}${r.outcome === "versioned" ? ` (version ${r.version})` : ""}.${workOrderNumber ? ` ${workOrderNumber} keeps its link.` : ""}`);
    } catch (e) {
      if (e instanceof ApiError && e.status === 409 && /already in that folder/.test(e.message)) { setPicking(false); setClash({ folderId, path }); }
      else setMsg((e as Error).message);
    }
  };
  const toComputer = async () => {
    try {
      const r = await saveToComputer(`/api/forms/filled/${filledId}/content`, fileName);
      if (r === "saved") done(`Saved ${fileName} to your computer.`);
      if (r === "downloaded") done(`Downloading ${fileName}. Your browser's download setting decides where it goes.`);
    } catch (e) { setMsg((e as Error).message); }
  };
  return (
    <>
      {can("files.upload") && <button className={className} onClick={() => setPicking(true)}>Save to Files…</button>}
      <button className={className} onClick={toComputer}>Save to my computer</button>
      {msg && <span className="save-note">{msg}</span>}
      {picking && <FolderPicker title={`Save ${fileName} to Files`} button="Save here" onClose={() => setPicking(false)}
        note={`It keeps the exact name ${fileName}.${workOrderNumber ? ` ${workOrderNumber} keeps its own copy and link.` : ""}`}
        onPick={(id, path) => save(id, path)} />}
      {clash && (
        <Modal title={`${fileName} is already in that folder`} onClose={() => setClash(null)}
          actions={<>
            <button className="rb" onClick={() => { setClash(null); setPicking(true); }}>Pick another folder</button>
            <button className="rb primary" onClick={() => save(clash.folderId, clash.path, true)}>Save as a new version of it</button>
          </>}>
          <p>{clash.path} already has a file named {fileName}. Names are never changed, so save it as that file's next version or pick another folder.</p>
        </Modal>
      )}
    </>
  );
}
