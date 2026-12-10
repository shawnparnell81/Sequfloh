import { useEffect, useRef, useState, type ReactNode } from "react";
import { MyDay } from "../lib/floor";
import { api, upload } from "../lib/api";
import { PRESENCE, patchFace, squarePhoto, useFace, type Presence } from "../lib/faces";
import { Face } from "./Face";
import { Link, useLocation, useNavigate } from "react-router-dom";
import { useAuth } from "../lib/auth";
import { useTabs } from "../lib/tabsContext";
import { adminPages, applyRailOrder, defaultRail, menuOrderStorageKey, moveRail, parseMenuOrder, samePaths, serializeMenuOrder, type RailEntry } from "../lib/stations";
import { SearchBar } from "./SearchBar";
import { NotificationBell } from "./NotificationBell";
import { AskButton } from "./AskButton";
import { UpdateBanner } from "./UpdateBanner";
import { BackButton } from "./BackButton";
import { ArrangeTopBar } from "./ArrangeTopBar";
import { useAppSettings } from "../lib/appSettings";
import { ACCENTS, logoUrl, setLook, setThemePref, useCompany, useLook, useThemePref, type ThemePref } from "../lib/company";
import { Toaster } from "../lib/toast";
import { PrintStamp } from "./PrintStamp";

const phonePins = ["/", "/work-orders", "/files", "/messages"];

function readStoredOrder(userId: string): string[] | null {
  try {
    return parseMenuOrder(localStorage.getItem(menuOrderStorageKey(userId)));
  } catch {
    return null;
  }
}

function writeStoredOrder(userId: string, paths: string[] | null) {
  try {
    const key = menuOrderStorageKey(userId);
    if (!paths) localStorage.removeItem(key);
    else localStorage.setItem(key, serializeMenuOrder(paths));
  } catch {
    // The bar still updates for this visit when the browser will not store it.
  }
}

function isOn(path: string, current: string) {
  return path === "/" ? current === "/" : current.startsWith(path);
}

/** Unread messages for the rail badge: checks every 20 seconds, on focus, and when a conversation is read. */
function useUnread(enabled: boolean) {
  const [n, setN] = useState(0);
  useEffect(() => {
    if (!enabled) { setN(0); return; }
    let live = true;
    const check = () => api<{ total: number }>("/api/messages/unread").then((r) => { if (live) setN(r.total); }).catch(() => undefined);
    check();
    const t = setInterval(check, 20000);
    window.addEventListener("focus", check); window.addEventListener("torqd:unread", check);
    return () => { live = false; clearInterval(t); window.removeEventListener("focus", check); window.removeEventListener("torqd:unread", check); };
  }, [enabled]);
  return n;
}

export function Shell({ children }: { children: ReactNode }) {
  const { state, signOut, can } = useAuth();
  const tabs = useTabs();
  const location = useLocation();
  const navigate = useNavigate();
  const [menu, setMenu] = useState(false);
  const [more, setMore] = useState(false);
  const [arrange, setArrange] = useState(false);
  const me = state.status === "signedIn" ? state.me : null;
  const userId = me?.id ?? "";
  const [orderFor, setOrderFor] = useState(userId);
  const [saved, setSaved] = useState<string[] | null>(() => (userId ? readStoredOrder(userId) : null));
  if (orderFor !== userId) {
    setOrderFor(userId);
    setSaved(userId ? readStoredOrder(userId) : null);
  }
  const showAdmin = adminPages.some((a) => a.perms.some(can));
  const unread = useUnread(can("messages.use"));
  const badge = (path: string) => path === "/messages" && unread > 0 ? <span className="rail-badge" aria-label={`${unread} unread messages`}>{unread > 99 ? "99+" : unread}</span> : null;
  const company = useCompany();
  const theme = useThemePref();
  const myLook = useLook();
  useAppSettings();
  const logo = logoUrl(company);
  const myFace = useFace(me?.id);
  const photoInput = useRef<HTMLInputElement>(null);
  const faceCall = async (run: () => Promise<Partial<{ photoAt: string | null; presence: Presence | null }>>) => {
    if (!me) return;
    try { patchFace(me.id, await run()); } catch (e) { window.alert(e instanceof Error ? e.message : "That didn't save. Try again."); }
  };
  const setPresence = (p: Presence | null) => faceCall(() => api<{ presence: Presence | null }>("/api/me/presence", { method: "PUT", body: { presence: p } }));
  const pickPhoto = (file?: File) => file && faceCall(async () => {
    const form = new FormData();
    form.append("file", await squarePhoto(file), "photo.jpg");
    return upload<{ photoAt: string }>("/api/me/photo", form);
  });
  const usual = defaultRail(showAdmin).filter((s) => !s.needs || [s.needs].flat().some(can));
  const nav = applyRailOrder(usual, saved);

  const storeOrder = (paths: string[]) => {
    if (!userId) return;
    if (samePaths(paths, usual.map((s) => s.path))) {
      writeStoredOrder(userId, null);
      setSaved(null);
    } else {
      writeStoredOrder(userId, paths);
      setSaved(paths);
    }
  };
  const moveItem = (path: string, dir: -1 | 1) => storeOrder(moveRail(nav.map((s) => s.path), path, dir));
  const link = (s: RailEntry) => <Link key={s.path} to={s.path} className={isOn(s.path, location.pathname) ? "on" : ""}>{s.label}{badge(s.path)}</Link>;

  return (
    <div className="app">
      <PrintStamp />
      <div className="rail no-print">
        <Link to="/" className="logo" aria-label="TORQ'D home">{logo ? <img className="company-logo" src={logo} alt={company.name ?? "Company logo"} /> : <><span className="stamp">T</span><span className="word">TORQ'D</span></>}</Link>
        <nav className="stations" aria-label="Stations">
          {nav.map(link)}
        </nav>
        <SearchBar />
        {userId && <NotificationBell userId={userId} />}
        <div className="me-wrap">
          <button className="me" onClick={() => setMenu((m) => !m)} aria-label="Account"><Face id={me?.id} name={me?.displayName ?? ""} /></button>
          <input ref={photoInput} type="file" accept="image/png,image/jpeg,image/webp,image/gif" hidden onChange={(e) => { pickPhoto(e.target.files?.[0]); e.target.value = ""; }} />
          {menu && (
            <div className="me-menu" onMouseLeave={() => setMenu(false)}>
              <div className="me-name">{me?.displayName}<small>{me?.email}</small></div>
              <div className="me-status" role="group" aria-label="Your status">
                {(Object.keys(PRESENCE) as Presence[]).map((p) => (
                  <button type="button" key={p} aria-pressed={myFace?.presence === p} className={myFace?.presence === p ? "on" : ""} onClick={() => setPresence(myFace?.presence === p ? null : p)}>
                    <span className={`face-dot ${p}`} />{PRESENCE[p]}
                  </button>
                ))}
              </div>
              <button type="button" onClick={() => { setMenu(false); photoInput.current?.click(); }}>{myFace?.photoAt ? "Change photo" : "Add a photo"}</button>
              {myFace?.photoAt && <button type="button" onClick={() => { setMenu(false); faceCall(() => api<{ photoAt: null }>("/api/me/photo", { method: "DELETE" })); }}>Remove photo</button>}
              <div className="me-theme" role="radiogroup" aria-label="Light or dark mode">
                <span>Mode</span>
                {([["light", "Light"], ["dark", "Dark"], ["", `Company (${company.mode === "dark" ? "dark" : "light"})`]] as [ThemePref, string][]).map(([v, label]) => (
                  <button key={v || "company"} type="button" role="radio" aria-checked={theme === v} className={theme === v ? "on" : ""} onClick={() => setThemePref(v)}>{label}</button>
                ))}
              </div>
              <div className="me-theme me-accent" role="radiogroup" aria-label="Accent color">
                <span>Accent</span>
                <button type="button" role="radio" aria-checked={!myLook.accent} className={`swatch company${!myLook.accent ? " on" : ""}`} style={company.color ? { background: company.color } : undefined} title="Company color" aria-label="Company color" onClick={() => setLook({ accent: null })} />
                {ACCENTS.map(([hex, label]) => (
                  <button key={hex} type="button" role="radio" aria-checked={myLook.accent === hex} className={`swatch${myLook.accent === hex ? " on" : ""}`} style={{ background: hex }} title={label} aria-label={label} onClick={() => setLook({ accent: hex })} />
                ))}
              </div>
              <div className="me-theme">
                <span>Look</span>
                <button type="button" aria-pressed={myLook.contrast} className={myLook.contrast ? "on" : ""} onClick={() => setLook({ contrast: !myLook.contrast })}>High contrast</button>
                <button type="button" aria-pressed={myLook.soft} className={myLook.soft ? "on" : ""} onClick={() => setLook({ soft: !myLook.soft })}>Soft cards</button>
              </div>
              <button type="button" onClick={() => { setMenu(false); setArrange(true); }}>Arrange the top bar</button>
              <button type="button" onClick={async () => { await signOut(); navigate("/"); }}>Sign out</button>
            </div>
          )}
        </div>
      </div>

      <div className="tabbar no-print" role="tablist" aria-label="Open pages">
        {tabs.state.tabs.map((t) => (
          <div key={t.path} role="tab" aria-selected={t.path === tabs.state.active} className={`tab ${t.path === tabs.state.active ? "on" : ""}`}>
            <Link to={t.path}>{t.title}</Link>
            <button className="x" aria-label={`Close ${t.title}`} onClick={() => tabs.close(t.path)}>×</button>
          </div>
        ))}
      </div>

      <main className="page"><UpdateBanner /><BackButton /><MyDay />{children}</main>
      <Toaster />

      <nav className="dock no-print" aria-label="Stations">
        {nav.filter((s) => phonePins.includes(s.path)).map(link)}
        <button onClick={() => setMore((m) => !m)} className={more ? "on" : ""}>More</button>
        {more && (
          <div className="dock-more" onClick={() => setMore(false)}>
            {nav.filter((s) => !phonePins.includes(s.path)).map((s) => <Link key={s.path} to={s.path}>{s.label}</Link>)}
          </div>
        )}
      </nav>
      {arrange && (
        <ArrangeTopBar
          items={nav}
          onMove={moveItem}
          onReset={() => storeOrder(usual.map((s) => s.path))}
          canReset={!samePaths(nav.map((s) => s.path), usual.map((s) => s.path))}
          onClose={() => setArrange(false)}
        />
      )}
      <AskButton />
    </div>
  );
}
