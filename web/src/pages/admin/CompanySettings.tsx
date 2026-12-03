import { useEffect, useState } from "react";
import { api, upload } from "../../lib/api";
import { applyCompany, logoUrl, type Company } from "../../lib/company";
import { AdminFrame } from "./AdminFrame";

const DEFAULT_COLOR = "#1f4e5a";

/** Admin: company name, logo, main color and light or dark mode. Blank keeps TORQ'D exactly as it looks now. */
export function CompanySettings() {
  const [c, setC] = useState<Company | null>(null);
  const [name, setName] = useState("");
  const [color, setColor] = useState<string | null>(null);
  const [mode, setMode] = useState<"light" | "dark">("light");
  const [msg, setMsg] = useState("");
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  const take = (x: Company) => { setC(x); setName(x.name ?? ""); setColor(x.color); setMode(x.mode); applyCompany(x); };
  useEffect(() => { api<Company>("/api/company").then(take).catch((e) => setError(e.message)); }, []);
  const run = async (f: () => Promise<Company>, done: string) => {
    setBusy(true); setError(""); setMsg("");
    try { take(await f()); setMsg(done); } catch (e) { setError((e as Error).message); } finally { setBusy(false); }
  };
  const save = () => run(() => api<Company>("/api/admin/company", { method: "PUT", body: { name, color, mode } }), "Saved.");
  const pickLogo = (file: File | undefined) => {
    if (!file) return;
    const f = new FormData(); f.append("file", file);
    run(() => upload<Company>("/api/admin/company/logo", f), "Logo uploaded.");
  };
  const logo = c ? logoUrl(c) : null;
  return (
    <AdminFrame title="Company" actions={<button className="btn primary" disabled={busy || !c} onClick={save}>Save</button>}>
      {error && <div className="error">{error}</div>}
      {msg && <div className="save-note">{msg}</div>}
      {c && <div className="company-form">
        <div className="setting-row">
          <div><b>Company name</b><small>Shown on the sign-in page and on printed chargebacks. Blank shows nothing extra.</small></div>
          <input className="company-name" value={name} maxLength={120} onChange={(e) => setName(e.target.value)} placeholder="Company name" />
        </div>
        <div className="setting-row">
          <div><b>Logo</b><small>PNG, JPG, GIF or WebP, up to 1 MB. Shown in the top bar and on the sign-in page in place of the TORQ'D mark. With no logo, the TORQ'D wordmark stays.</small></div>
          {logo ? <img className="company-logo-preview" src={logo} alt="Company logo" /> : <span className="muted">TORQ'D wordmark</span>}
          <label className="btn ghost">Upload logo<input type="file" accept=".png,.jpg,.jpeg,.gif,.webp" hidden onChange={(e) => { pickLogo(e.target.files?.[0]); e.target.value = ""; }} /></label>
          {logo && <button className="btn ghost" disabled={busy} onClick={() => run(() => api<Company>("/api/admin/company/logo", { method: "DELETE" }), "Logo removed.")}>Remove logo</button>}
        </div>
        <div className="setting-row">
          <div><b>Main color</b><small>Used for the logo mark, buttons, links and highlights. Use default keeps TORQ'D's petrol-teal.</small></div>
          <input type="color" value={color ?? DEFAULT_COLOR} onChange={(e) => setColor(e.target.value)} aria-label="Main color" />
          <span className="mono">{color ?? "Default"}</span>
          {color && <button className="btn ghost" onClick={() => setColor(null)}>Use default</button>}
        </div>
        <div className="setting-row">
          <div><b>Light or dark mode</b><small>For everyone using the app. Printouts stay on white paper. Light by default.</small></div>
          <label className="check"><input type="radio" name="mode" checked={mode === "light"} onChange={() => setMode("light")} /> Light</label>
          <label className="check"><input type="radio" name="mode" checked={mode === "dark"} onChange={() => setMode("dark")} /> Dark</label>
        </div>
      </div>}
    </AdminFrame>
  );
}
