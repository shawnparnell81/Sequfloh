import { useEffect, useRef, useState, type ReactNode } from "react";
import { MyDay } from "../lib/floor";
import { api, upload } from "../lib/api";
import { PRESENCE, patchFace, squarePhoto, useFace, type Presence } from "../lib/faces";
import { Face } from "./Face";
import { Link, useLocation, useNavigate } from "react-router-dom";
import { useAuth } from "../lib/auth";
import { useTabs } from "../lib/tabsContext";
import { headingTarget, orderSections, sectionLabel, type SectionId } from "../lib/tabs";
import { adminPages, menuOrderStorageKey, moveRail, parseMenuOrder, samePaths, serializeMenuOrder } from "../lib/stations";
import { moduleBar, registeredPaths, showMessages, type BarModule, type ModuleId } from "../lib/modules";
import { ShellModuleStripProvider } from "../lib/moduleNav";
import { SearchBar } from "./SearchBar";
import { NotificationBell } from "./NotificationBell";
import { AskButton } from "./AskButton";
import { UpdateBanner } from "./UpdateBanner";
import { BackButton } from "./BackButton";
import { ArrangeTopBar } from "./ArrangeTopBar";
import { useAppSettings } from "../lib/appSettings";
import { loadAccountPrefs, patchAccountPrefs, useAccountPrefs } from "../lib/userPrefs";
import { ACCENTS, logoUrl, setLook, setThemePref, useCompany, useLook, useThemePref, type ThemePref } from "../lib/company";
import { Toaster } from "../lib/toast";
import { PrintStamp } from "./PrintStamp";
import { TabPageExtras } from "./TabPageExtras";

const phonePins = ["/", "/work-orders", "/files", "/messages"];
const pinLabel: Record<string, string> = { "/": "Floor", "/work-orders": "Work Orders", "/files": "Files", "/messages": "Messages" };
const pinNeeds: Record<string, string[]> = { "/": ["wo.view"], "/work-orders": ["wo.view"], "/files": ["files.view"], "/messages": ["messages.use"] };

function MessagesIcon() {
  return (
    <svg width="18" height="18" viewBox="0 0 24 24" aria-hidden="true" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round">
      <rect x="3" y="5" width="18" height="14" rx="2" />
      <path d="M3 7l9 6 9-6" />
    </svg>
  );
}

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
  const prefs = useAccountPrefs();
  useEffect(() => { if (userId) void loadAccountPrefs(); }, [userId]);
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
  const menuSaved = "menuOrder" in prefs ? (prefs.menuOrder ?? null) : saved;
  const bar = moduleBar(can, showAdmin, menuSaved, location.pathname, location.search, registeredPaths, prefs.pageOrder ?? null);
  const usualPaths = moduleBar(can, showAdmin, null).map((m) => m.path);
  const active = bar.find((m) => m.on);
  const showStrip = !!active && active.pages.length > 0;
  const messagesOn = showMessages(can);

  const storeOrder = (paths: string[]) => {
    if (!userId) return;
    if (samePaths(paths, usualPaths)) {
      writeStoredOrder(userId, null);
      setSaved(null);
      void patchAccountPrefs({ menuOrder: null });
    } else {
      writeStoredOrder(userId, paths);
      setSaved(paths);
      void patchAccountPrefs({ menuOrder: paths });
    }
  };
  const moveItem = (path: string, dir: -1 | 1) => storeOrder(moveRail(bar.map((m) => m.path), path, dir));
  const pinLink = (path: string) => (
    <Link key={path} to={path} className={isOn(path, location.pathname) ? "on" : ""}>{pinLabel[path]}{badge(path)}</Link>
  );
  const morePages = (m: BarModule) => m.id === "admin"
    ? adminPages.filter((a) => a.perms.some(can)).map((a) => ({ path: a.path, label: a.label }))
    : m.pages.filter((p) => !phonePins.includes(p.path.split("?")[0]));

  return (
    <ShellModuleStripProvider>
    <div className={`app${showStrip ? " has-modstrip" : ""}`}>
      <PrintStamp />
      <div className="rail no-print">
        <Link to="/" className="logo" aria-label="TORQ'D home">{logo ? <img className="company-logo" src={logo} alt={company.name ?? "Company logo"} /> : <><span className="stamp">T</span><span className="word">TORQ'D</span></>}</Link>
        <nav className="stations" aria-label="Modules">
          {bar.map((m) => <Link key={m.id} to={headingTarget(m.id, m.landing, tabs.state.sections.find((sec) => sec.id === m.id))} className={m.on ? "on" : ""}>{m.label}</Link>)}
        </nav>
        <div className="rail-end">
          {messagesOn && <Link to="/messages" className={`msg-link${isOn("/messages", location.pathname) ? " on" : ""}`} aria-label={unread > 0 ? `Messages, ${unread} unread` : "Messages"}><MessagesIcon />{badge("/messages")}</Link>}
          <SearchBar />
          <AskButton />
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
                {([["light", "Light"], ["dark", "Dark"], ["system", "Match system"], ["", `Company (${company.mode === "dark" ? "dark" : "light"})`]] as [ThemePref, string][]).map(([v, label]) => (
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
              <button type="button" onClick={() => { setMenu(false); navigate("/me/settings"); }}>My settings</button>
              <button type="button" onClick={() => { setMenu(false); setArrange(true); }}>Arrange the top bar</button>
              <button type="button" onClick={async () => { await signOut(); navigate("/"); }}>Sign out</button>
            </div>
          )}
        </div>
        </div>
      </div>
      {showStrip && active && (
        <nav className="substrip modstrip no-print" aria-label={`${active.label} pages`}>
          {active.pages.map((p) => <Link key={p.path} to={p.path} className={p.on ? "on" : ""}>{p.label}</Link>)}
        </nav>
      )}

      <div className="workbar no-print">
        <BackButton />
        <OpenTabs barIds={bar.map((m) => m.id)} />
        <MyDay />
      </div>

      <main className="page"><UpdateBanner />{children}<TabPageExtras /></main>
      <Toaster />

      <nav className="dock no-print" aria-label="Stations">
        {phonePins.filter((path) => pinNeeds[path].some(can)).map(pinLink)}
        <button onClick={() => setMore((m) => !m)} className={more ? "on" : ""}>More</button>
        {more && (
          <div className="dock-more" onClick={() => setMore(false)}>
            {bar.map((m) => {
              const pages = morePages(m);
              if (!pages.length) return null;
              return (
                <div key={m.id}>
                  <div className="dock-group">{m.label}</div>
                  {pages.map((p) => <Link key={p.path} to={p.path}>{p.label}</Link>)}
                </div>
              );
            })}
          </div>
        )}
      </nav>
      {arrange && (
        <ArrangeTopBar
          items={bar.map((m) => ({ path: m.path, label: m.label }))}
          onMove={moveItem}
          onReset={() => storeOrder(usualPaths)}
          canReset={!samePaths(bar.map((m) => m.path), usualPaths)}
          onClose={() => setArrange(false)}
        />
      )}
    </div>
    </ShellModuleStripProvider>
  );
}

function OpenTabs({ barIds }: { barIds: ModuleId[] }) {
  const tabs = useTabs();
  const { pathname } = useLocation();
  const order: SectionId[] = [...barIds, "messages", "account"];
  const sections = orderSections(tabs.state, order);
  const row = useRef<HTMLDivElement>(null);
  // One row for every open page. It scrolls sideways when full, with the current page kept in view.
  useEffect(() => { row.current?.querySelector(".tab.on")?.scrollIntoView({ block: "nearest", inline: "nearest" }); }, [pathname, tabs.state]);
  return (
    <div className="tabbar" role="tablist" aria-label="Open pages" ref={row}>
      {sections.map((sec) => (
        <div key={sec.id} className="tabgroup" role="group" aria-label={sectionLabel(sec.id)}>
          {sec.pages.map((p) => {
            const on = sec.id === tabs.state.active && p.path === sec.active;
            return (
              <div key={p.path} role="tab" aria-selected={on} className={`tab${on ? " on" : ""}`} title={`${sectionLabel(sec.id)} · ${p.title}`}>
                <Link to={p.path}>{p.title}</Link>
                <button type="button" className="x" aria-label={`Close ${p.title}`} onClick={() => tabs.close(p.path, order)}>×</button>
              </div>
            );
          })}
        </div>
      ))}
    </div>
  );
}
