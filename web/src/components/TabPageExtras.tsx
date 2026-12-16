import { useCallback, useEffect, useRef, useState } from "react";
import { Link, useLocation, useNavigate } from "react-router-dom";
import { api, ApiError, upload, type UploadResult } from "../lib/api";
import { useAuth } from "../lib/auth";
import { fromInput, sendInPieces, type Picked } from "../lib/files";
import { type FilledRow, type FormRow } from "../lib/forms";
import { matchBlank, pageCanShowForms, sectionsOnPage } from "../lib/tabForms";
import { uploadKey } from "../lib/tabPages";
import { openFull } from "../lib/wo";
import { fmtDate } from "../pages/admin/AdminFrame";
import { UploadResults } from "../pages/files/UploadResults";
import { FillDialog } from "../pages/forms/Shared";
import { Modal } from "./Modal";

function FillBlank({ form, onClose }: { form: FormRow; onClose: () => void }) {
  const navigate = useNavigate();
  return (
    <FillDialog title={`Fill ${form.title}`} fileName={form.fileName} note="The blank isn't touched. The filled copy opens full screen." onClose={onClose}
      onGo={async (body) => {
        const r = await api<{ id: string }>(`/api/forms/${form.id}/fill`, { method: "POST", body });
        onClose();
        openFull(`/view/filled/${r.id}`, `filled-${r.id}`);
        navigate(`/forms/filled/${r.id}`);
      }} />
  );
}

/** Starts a filled copy of the blank form for this section. One blank opens straight away. Several ask which one. */
export function AddBlankButton({ tab, section, label, onMissing }: { tab: string; section: string; label: string; onMissing?: () => void }) {
  const { can } = useAuth();
  const [forms, setForms] = useState<FormRow[] | null>(null);
  const [picking, setPicking] = useState<FormRow[] | null>(null);
  const [filling, setFilling] = useState<FormRow | null>(null);
  const [note, setNote] = useState("");
  useEffect(() => { api<FormRow[]>("/api/forms").then(setForms).catch(() => setForms([])); }, []);
  const ofSection = (rows: FormRow[]) => rows.filter((f) => {
    const hit = matchBlank(f);
    return hit.status === "match" && hit.tab === tab && hit.section === section;
  });
  const start = async () => {
    let rows = forms;
    if (!rows) {
      try { rows = await api<FormRow[]>("/api/forms"); setForms(rows); }
      catch { rows = []; setForms([]); }
    }
    const matches = ofSection(rows);
    if (matches.length === 0) {
      if (onMissing) onMissing();
      else setNote(`There is no blank ${section} form in Blank forms.`);
      return;
    }
    if (!can("forms.fill")) { setNote("Starting a filled copy needs the Fill forms permission."); return; }
    if (matches.length === 1) setFilling(matches[0]);
    else setPicking(matches);
  };
  return (
    <>
      <button type="button" className="btn" onClick={start}>{label}</button>
      {note && <Modal title={label} onClose={() => setNote("")}><p>{note}</p></Modal>}
      {picking && (
        <Modal title={label} onClose={() => setPicking(null)}>
          <div className="tab-pick">
            {picking.map((f) => <button type="button" key={f.id} className="btn" onClick={() => { setPicking(null); setFilling(f); }}>{f.title} <span className="mono">{f.fileName}</span></button>)}
          </div>
        </Modal>
      )}
      {filling && <FillBlank form={filling} onClose={() => setFilling(null)} />}
    </>
  );
}

function TabForms({ pathname, search }: { pathname: string; search: string }) {
  const { can } = useAuth();
  const [forms, setForms] = useState<FormRow[] | null>(null);
  const [filled, setFilled] = useState<FilledRow[]>([]);
  const [filling, setFilling] = useState<FormRow | null>(null);
  const load = useCallback(() => {
    api<FormRow[]>("/api/forms").then(async (rows) => {
      setForms(rows);
      const ids = sectionsOnPage(rows, pathname, search).flatMap((s) => s.forms.map((f) => f.id));
      if (ids.length === 0) { setFilled([]); return; }
      const lists = await Promise.all(ids.map((id) => api<FilledRow[]>(`/api/forms/filled?templateId=${id}`).catch(() => [] as FilledRow[])));
      setFilled(lists.flat());
    }).catch(() => { setForms([]); setFilled([]); });
  }, [pathname, search]);
  useEffect(() => { load(); }, [load]);
  useEffect(() => {
    const on = () => load();
    window.addEventListener("torqd-saved", on);
    return () => window.removeEventListener("torqd-saved", on);
  }, [load]);
  const sections = forms ? sectionsOnPage(forms, pathname, search) : [];
  if (!forms || sections.length === 0) return null;
  return (
    <div>
      <p className="muted hint">These blanks stay in Blank forms. Fill a new copy leaves the blank as it is. The copy is saved in Filled forms and listed in its section here.</p>
      {sections.map((s) => {
        const copies = filled.filter((f) => s.forms.some((b) => b.id === f.templateId)).sort((a, b) => b.updatedAt.localeCompare(a.updatedAt));
        return (
          <div key={s.section}>
            <div className="section-label">{s.section}</div>
            {s.forms.map((f) => (
              <div key={f.id} className="tab-form-row">
                <span className="grow"><Link to={`/forms/${f.id}`}>{f.title}</Link> <span className="mono muted">{f.fileName}</span></span>
                {can("forms.fill") && !f.isRetired && <button type="button" className="btn" onClick={() => setFilling(f)}>Fill a new copy</button>}
              </div>
            ))}
            {copies.length === 0 && <p className="muted">No filled copies yet.</p>}
            {copies.map((f) => (
              <div key={f.id} className="tab-form-row">
                <span className="grow"><Link to={`/forms/filled/${f.id}`}>{f.reference ?? f.fileName}</Link> <span className="muted">{f.status}</span></span>
                <span className="mono muted">{f.fileName}</span>
                <span className="muted">{fmtDate(f.updatedAt)}</span>
              </div>
            ))}
          </div>
        );
      })}
      {filling && <FillBlank form={filling} onClose={() => setFilling(null)} />}
    </div>
  );
}

type TabFile = { id: string; name: string; path: string; size: number; updatedAt: string };

function TabUploads({ folderKey }: { folderKey: string }) {
  const { can } = useAuth();
  const filesInput = useRef<HTMLInputElement>(null);
  const folderInput = useRef<HTMLInputElement>(null);
  const [place, setPlace] = useState("");
  const [rows, setRows] = useState<TabFile[]>([]);
  const [busy, setBusy] = useState("");
  const [error, setError] = useState("");
  const [results, setResults] = useState<UploadResult[] | null>(null);
  const [pending, setPending] = useState<Map<string, Picked>>(new Map());
  const load = useCallback(() => {
    api<{ place: string; files: TabFile[] }>(`/api/files/tabs/${folderKey}`).then((d) => { setPlace(d.place); setRows(d.files); setError(""); }).catch((e) => setError(e.message));
  }, [folderKey]);
  useEffect(() => { load(); }, [load]);
  const send = async (items: Picked[], mode: "new" | "version") => {
    if (items.length === 0) return;
    const label = mode === "version" ? "Saving new versions" : `Uploading ${items.length} ${items.length === 1 ? "file" : "files"}`;
    setBusy(`${label}…`);
    setError("");
    try {
      const all = await sendInPieces<Picked, UploadResult>(items, {
        progress: (done, total) => setBusy(`${label}… ${done} of ${total} done`),
        send: async (piece) => {
          const form = new FormData();
          form.append("mode", mode);
          for (const it of piece) { form.append("files", it.file, it.path.split("/").pop() || it.path); form.append("paths", it.path); }
          return (await upload<{ results: UploadResult[] }>(`/api/files/tabs/${folderKey}/upload`, form)).results;
        },
        fail: (it, why) => ({ path: it.path, outcome: "invalid", message: why === "unreadable" ? "This file could not be read." : why || "Upload failed" }),
      });
      const keep = new Map(mode === "version" ? pending : []);
      items.forEach((it) => keep.set(it.path, it));
      for (const x of all) if (x.outcome !== "conflict") keep.delete(x.path);
      setPending(keep);
      setResults((prev) => (mode === "version" && prev ? [...prev.filter((p) => !all.some((x) => x.path === p.path)), ...all] : all));
      await load();
    } catch (e) { setError(e instanceof ApiError ? e.message : (e as Error).message); }
    setBusy("");
  };
  const remove = async (file: TabFile) => {
    if (!confirm(`Delete ${file.name}? This can't be undone.`)) return;
    try { await api(`/api/files/${file.id}`, { method: "DELETE" }); await load(); }
    catch (e) { setError((e as Error).message); }
  };
  return (
    <div>
      <div className="section-label">Documents</div>
      <p className="muted hint">{place ? `Saved in File Room at ${place}.` : "Saved in the File Room with this tab."} A folder keeps its subfolders.</p>
      {error && <div className="error" onClick={() => setError("")}>{error}</div>}
      <div className="tab-form-row">
        <button type="button" className="btn" disabled={!!busy} onClick={() => filesInput.current?.click()}>{busy || "Upload file"}</button>
        <button type="button" className="btn dark" disabled={!!busy} onClick={() => folderInput.current?.click()}>Upload folder</button>
      </div>
      <input ref={filesInput} type="file" multiple hidden onChange={(e) => { send(fromInput(e.target.files), "new"); e.target.value = ""; }} />
      <input ref={folderInput} type="file" multiple hidden {...{ webkitdirectory: "", directory: "" }} onChange={(e) => { send(fromInput(e.target.files), "new"); e.target.value = ""; }} />
      {rows.length === 0 && <p className="muted">No documents yet.</p>}
      {rows.map((f) => (
        <div key={f.id} className="tab-form-row">
          <a className="grow mono" href={`/api/files/tabs/${folderKey}/files/${f.id}/content`}>{f.path}</a>
          {can("files.delete") && <button type="button" className="mini ghost danger-text" onClick={() => remove(f)}>Delete</button>}
        </div>
      ))}
      {results && <UploadResults results={results} pending={pending} onVersion={(items) => send(items, "version")} onClose={() => setResults(null)} />}
    </div>
  );
}

/** Blank forms for this tab, and Upload file / Upload folder where the tab does not already have them. */
export function TabPageExtras() {
  const { pathname, search } = useLocation();
  const key = uploadKey(pathname, search);
  const forms = pageCanShowForms(pathname, search);
  if (!key && !forms) return null;
  return (
    <section className="content tab-extra no-print">
      {forms && <TabForms pathname={pathname} search={search} />}
      {key && <TabUploads folderKey={key} />}
    </section>
  );
}
