import { useEffect, useState } from "react";
import { api, type Browse } from "../lib/api";
import { useAuth } from "../lib/auth";
import { companyLandingPath } from "../lib/appSettings";
import { ACCENTS, NO_LOOK, replaceLook, setThemePref, useCompany, useLook, useThemePref, type ThemePref } from "../lib/company";
import { setPersonalDate } from "../lib/dates";
import { moduleBar, registeredPaths } from "../lib/modules";
import { adminPages, menuOrderStorageKey, moveRail } from "../lib/stations";
import { accountPrefs, orderByKey, patchAccountPrefs, useAccountPrefs } from "../lib/userPrefs";
import { Hero } from "../components/Hero";

const DATES = ["MM/DD/YYYY", "DD/MM/YYYY", "YYYY-MM-DD"];
const PAGES: [string, string][] = [
  ["/", "Shop Floor"], ["/my-day", "My Day"], ["/work-orders", "Work Orders"], ["/quality", "Quality"],
  ["/engineering", "Engineering"], ["/files", "Files"], ["/forms", "Forms"], ["/time", "Time"], ["/reports", "Reports"], ["/messages", "Messages"],
];

/** Every signed-in person. Saved on their account. Blank follows Admin · Company and the usual order. */
export function MySettings() {
  const { can, state } = useAuth();
  const company = useCompany();
  const theme = useThemePref();
  const myLook = useLook();
  const prefs = useAccountPrefs();
  const userId = state.status === "signedIn" ? state.me.id : "";
  const [date, setDate] = useState(prefs.dateFormat || "");
  const [landing, setLanding] = useState(prefs.landing || "");
  const [folders, setFolders] = useState<{ id: string; name: string }[] | null>(null);
  const [msg, setMsg] = useState("");
  const showAdmin = adminPages.some((a) => a.perms.some(can));
  const bar = moduleBar(can, showAdmin, null, "/", "", registeredPaths, prefs.pageOrder ?? null);
  const folderOrder = prefs.folderOrder?.root;

  useEffect(() => { setDate(prefs.dateFormat || ""); setLanding(prefs.landing || ""); }, [prefs.dateFormat, prefs.landing]);
  useEffect(() => {
    if (!can("files.view")) return;
    api<Browse>("/api/files/browse").then((d) => setFolders(orderByKey(d.folders, (f) => f.id, folderOrder))).catch(() => setFolders(null));
  }, [can, folderOrder]);

  const save = async (change: Parameters<typeof patchAccountPrefs>[0], note: string) => {
    setMsg("");
    try { await patchAccountPrefs(change); setMsg(note); }
    catch (e) { setMsg((e as Error).message); }
  };

  const resetLook = async () => {
    await save({ theme: null, look: null, dateFormat: null, landing: null }, "Back to the company default.");
    setThemePref("", true);
    replaceLook(NO_LOOK, true);
    setPersonalDate(null);
    setDate("");
    setLanding("");
  };

  const movePages = (moduleId: string, paths: string[], path: string, dir: -1 | 1) => {
    const next = { ...(accountPrefs().pageOrder ?? {}), [moduleId]: moveRail(paths, path, dir) };
    void save({ pageOrder: next }, "Saved.");
  };

  const moveFolders = (id: string, dir: -1 | 1) => {
    if (!folders) return;
    const ids = moveRail(folders.map((f) => f.id), id, dir);
    setFolders(orderByKey(folders, (f) => f.id, ids));
    void save({ folderOrder: { ...(accountPrefs().folderOrder ?? {}), root: ids } }, "Saved.");
  };

  return (
    <>
      <Hero title="My settings" kicker="Your account" actions={<button className="btn" onClick={resetLook}>Reset to company default</button>} />
      <section className="content">
        {msg && <div className="save-note">{msg}</div>}
        <p className="muted">These follow you to other computers. Anything you leave on the company choice uses Admin · Company, or the usual order.</p>
        <div className="company-form">
          <div className="setting-row">
            <div><b>Light or dark</b><small>Company is {company.mode}. Match system follows this computer.</small></div>
            {([["", "Company"], ["light", "Light"], ["dark", "Dark"], ["system", "Match system"]] as [ThemePref, string][]).map(([v, label]) => (
              <label key={v || "company"} className="check"><input type="radio" name="my-theme" checked={theme === v} onChange={() => setThemePref(v)} /> {label}</label>
            ))}
          </div>
          <div className="setting-row">
            <div><b>Accent</b><small>Company color unless you pick one. Printouts keep the company color.</small></div>
            <button type="button" className={`swatch company${!myLook.accent ? " on" : ""}`} style={company.color ? { background: company.color } : undefined} aria-label="Company color" onClick={() => replaceLook({ ...myLook, accent: null })} />
            {ACCENTS.map(([hex, label]) => (
              <button key={hex} type="button" className={`swatch${myLook.accent === hex ? " on" : ""}`} style={{ background: hex }} aria-label={label} title={label} onClick={() => replaceLook({ ...myLook, accent: hex })} />
            ))}
          </div>
          <div className="setting-row">
            <div><b>Text size</b><small>Makes everything on the page bigger, not just the words.</small></div>
            {([["normal", "Normal"], ["large", "Large"], ["xlarge", "Extra large"]] as const).map(([v, label]) => (
              <label key={v} className="check"><input type="radio" name="my-text" checked={myLook.text === v} onChange={() => replaceLook({ ...myLook, text: v })} /> {label}</label>
            ))}
          </div>
          <div className="setting-row">
            <div><b>Compact tables</b><small>Tighter rows, so more fits on the screen. Table columns are chosen with Columns above each list.</small></div>
            <label className="check"><input type="checkbox" checked={myLook.compact} onChange={(e) => replaceLook({ ...myLook, compact: e.target.checked })} aria-label="Compact tables" /></label>
          </div>
          <div className="setting-row">
            <div><b>High contrast</b><small>Off until you turn it on.</small></div>
            <label className="check"><input type="checkbox" checked={myLook.contrast} onChange={(e) => replaceLook({ ...myLook, contrast: e.target.checked })} aria-label="High contrast" /></label>
          </div>
          <div className="setting-row">
            <div><b>Soft cards</b><small>Off until you turn it on.</small></div>
            <label className="check"><input type="checkbox" checked={myLook.soft} onChange={(e) => replaceLook({ ...myLook, soft: e.target.checked })} aria-label="Soft cards" /></label>
          </div>
          <div className="setting-row">
            <div><b>Date format</b><small>Company is the format in More settings, or MM/DD/YYYY.</small></div>
            <select value={date} aria-label="Date format" onChange={(e) => { const v = e.target.value; setDate(v); setPersonalDate(v || null); void save({ dateFormat: v || null }, "Saved."); }}>
              <option value="">Company default</option>
              {DATES.map((d) => <option key={d} value={d}>{d}</option>)}
            </select>
          </div>
          <div className="setting-row">
            <div><b>Start page</b><small>Used when you sign in fresh. Company start is {PAGES.find((p) => p[0] === companyLandingPath())?.[1] ?? "Shop Floor"}. Open tabs still come back.</small></div>
            <select value={landing} aria-label="Start page" onChange={(e) => { const v = e.target.value; setLanding(v); void save({ landing: v || null }, "Saved."); }}>
              <option value="">Company default</option>
              {PAGES.map(([path, label]) => <option key={path} value={path}>{label}</option>)}
            </select>
          </div>
        </div>

        <h2 className="section-label">Top tabs</h2>
        <p className="muted">The same order as Arrange the top bar. Up and down. Saved on your account.</p>
        <OrderList items={moduleBar(can, showAdmin, "menuOrder" in prefs ? (prefs.menuOrder ?? null) : null, "/", "", registeredPaths).map((m) => ({ id: m.path, label: m.label }))}
          onMove={(id, dir, ids) => {
            const next = moveRail(ids, id, dir);
            if (userId) { try { localStorage.setItem(menuOrderStorageKey(userId), JSON.stringify({ paths: next })); } catch { /* this visit still updates */ } }
            void save({ menuOrder: next }, "Saved.");
          }}
          onReset={() => { if (userId) { try { localStorage.removeItem(menuOrderStorageKey(userId)); } catch { /* ignore */ } } void save({ menuOrder: null }, "Usual order."); }} />

        <h2 className="section-label">Pages under each tab</h2>
        {bar.filter((m) => m.pages.length > 1).map((m) => (
          <div key={m.id}>
            <p className="muted">{m.label}</p>
            <OrderList items={m.pages.map((p) => ({ id: p.path, label: p.label }))}
              onMove={(id, dir, ids) => movePages(m.id, ids, id, dir)}
              onReset={() => { const next = { ...(accountPrefs().pageOrder ?? {}) }; delete next[m.id]; void save({ pageOrder: next }, "Usual order."); }} />
          </div>
        ))}

        {can("files.view") && <>
          <h2 className="section-label">Folders</h2>
          <p className="muted">The folders at the top of Files. Up and down. New folders stay at the end until you move them.</p>
          {folders && folders.length > 0 && <OrderList items={folders.map((f) => ({ id: f.id, label: f.name }))} onMove={(id, dir) => moveFolders(id, dir)}
            onReset={() => { const next = { ...(accountPrefs().folderOrder ?? {}) }; delete next.root; void save({ folderOrder: next }, "Name order."); }} />}
          {folders && folders.length === 0 && <p className="muted">No folders yet.</p>}
        </>}
      </section>
    </>
  );
}

function OrderList({ items, onMove, onReset }: { items: { id: string; label: string }[]; onMove: (id: string, dir: -1 | 1, ids: string[]) => void; onReset: () => void }) {
  const ids = items.map((i) => i.id);
  return (
    <ol className="rail-order">
      {items.map((item, i) => (
        <li key={item.id}>
          <span className="name">{item.label}</span>
          <span className="moves">
            <button type="button" className="btn" aria-label={`Move ${item.label} up`} disabled={i === 0} onClick={() => onMove(item.id, -1, ids)}>Up</button>
            <button type="button" className="btn" aria-label={`Move ${item.label} down`} disabled={i === items.length - 1} onClick={() => onMove(item.id, 1, ids)}>Down</button>
          </span>
        </li>
      ))}
      <li><button type="button" className="btn ghost" onClick={onReset}>Put the usual order back</button></li>
    </ol>
  );
}
