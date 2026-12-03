import { useEffect, useState } from "react";
import { api } from "../../lib/api";
import { applyDisplay, type AppValues } from "../../lib/appSettings";
import { AdminFrame } from "./AdminFrame";

type Field = { key: string; label: string; help: string; kind: "bool" | "int" | "text" | "choice" | "time"; min: number; max: number; choices: string[] | null; maxLength: number };
type Area = { key: string; label: string; help: string; fields: Field[] };
type Data = { areas: Area[]; values: AppValues };

/** Admin · Settings: one tab per area (General, Work instructions, Tracking, Validation / FAI, Notifications, Revision format, Display, Export, Security, Day clock). */
export function AppSettings() {
  const [data, setData] = useState<Data | null>(null);
  const [tab, setTab] = useState("");
  const [draft, setDraft] = useState<Record<string, boolean | number | string>>({});
  const [msg, setMsg] = useState("");
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  useEffect(() => { api<Data>("/api/admin/settings").then((d) => { setData(d); setTab(d.areas[0].key); setDraft(d.values[d.areas[0].key]); }).catch((e) => setError(e.message)); }, []);
  const area = data?.areas.find((a) => a.key === tab);
  const pick = (k: string) => { if (!data) return; setTab(k); setDraft(data.values[k]); setMsg(""); setError(""); };
  const set = (k: string, v: boolean | number | string) => setDraft((d) => ({ ...d, [k]: v }));
  const save = async () => {
    if (!data || !area) return;
    setBusy(true); setError(""); setMsg("");
    try {
      const saved = await api<Record<string, boolean | number | string>>(`/api/admin/settings/${area.key}`, { method: "PUT", body: draft });
      const values = { ...data.values, [area.key]: saved };
      setData({ ...data, values }); setDraft(saved); applyDisplay(values); setMsg("Saved.");
    } catch (e) { setError((e as Error).message); } finally { setBusy(false); }
  };
  return (
    <AdminFrame title="Settings" actions={<button className="btn primary" disabled={busy || !area} onClick={save}>Save</button>}>
      {error && <div className="error" onClick={() => setError("")}>{error}</div>}
      {data && <nav className="substrip inpage no-print" aria-label="Settings areas">
        {data.areas.map((a) => <a key={a.key} className={tab === a.key ? "on" : ""} onClick={() => pick(a.key)}>{a.label}</a>)}
      </nav>}
      {area && <div className="company-form">
        <p className="muted">{area.help} Every on/off setting starts off.</p>
        {area.fields.map((f) => (
          <div className="setting-row" key={f.key}>
            <div><b>{f.label}</b><small>{f.help}</small></div>
            {f.kind === "bool" && <label className="check"><input type="checkbox" checked={draft[f.key] === true} onChange={(e) => set(f.key, e.target.checked)} /> {draft[f.key] === true ? "On" : "Off"}</label>}
            {f.kind === "int" && <input type="number" min={f.min} max={f.max} value={Number(draft[f.key] ?? 0)} onChange={(e) => set(f.key, e.target.value === "" ? 0 : Number(e.target.value))} />}
            {f.kind === "text" && <input className="company-name" value={String(draft[f.key] ?? "")} maxLength={f.maxLength} onChange={(e) => set(f.key, e.target.value)} />}
            {f.kind === "time" && <input type="time" value={String(draft[f.key] ?? "")} onChange={(e) => set(f.key, e.target.value)} />}
            {f.kind === "choice" && <select value={String(draft[f.key] ?? "")} onChange={(e) => set(f.key, e.target.value)}>{f.choices?.map((c) => <option key={c} value={c}>{c}</option>)}</select>}
          </div>
        ))}
        {msg && <span className="save-note">{msg}</span>}
      </div>}
    </AdminFrame>
  );
}
