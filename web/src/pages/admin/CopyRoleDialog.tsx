import { useState } from "react";
import { api } from "../../lib/api";
import { Modal } from "../../components/Modal";

/** Asks only for the new role's name and description, then copies the source role's permissions and other settings. */
export function CopyRoleDialog({ source, onClose, onCopied }: { source: { id: string; name: string }; onClose: () => void; onCopied: (id: string) => void }) {
  const [name, setName] = useState("");
  const [description, setDescription] = useState("");
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState("");

  const save = async () => {
    setSaving(true);
    setError("");
    try {
      const r = await api<{ id: string }>(`/api/roles/${source.id}/copy`, { method: "POST", body: { name, description } });
      onCopied(r.id);
    } catch (e) {
      setError((e as Error).message);
    } finally {
      setSaving(false);
    }
  };

  return (
    <Modal title={`Copy ${source.name}`} onClose={saving ? () => undefined : onClose} actions={
      <button type="button" className="rb primary" disabled={saving || !name.trim()} onClick={save}>{saving ? "Saving…" : "Save"}</button>
    }>
      {error && <div className="error">{error}</div>}
      <div className="fields">
        <label>Role name<input value={name} onChange={(e) => setName(e.target.value)} autoFocus /></label>
        <label>Description<input value={description} onChange={(e) => setDescription(e.target.value)} /></label>
      </div>
    </Modal>
  );
}
