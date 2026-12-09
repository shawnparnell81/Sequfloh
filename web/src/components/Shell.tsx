import { useEffect, useState, type ReactNode } from "react";
import { MyDay } from "../lib/floor";
import { api } from "../lib/api";
import { Link, useLocation, useNavigate } from "react-router-dom";
import { useAuth } from "../lib/auth";
import { useTabs } from "../lib/tabsContext";
import { adminPages, menuStations } from "../lib/stations";
import { SearchBar } from "./SearchBar";
import { AskButton } from "./AskButton";
import { UpdateBanner } from "./UpdateBanner";
import { BackButton } from "./BackButton";
import { useAppSettings } from "../lib/appSettings";
import { logoUrl, useCompany } from "../lib/company";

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
  const me = state.status === "signedIn" ? state.me : null;
  const showAdmin = adminPages.some((a) => a.perms.some(can));
  const unread = useUnread(can("messages.use"));
  const badge = (path: string) => path === "/messages" && unread > 0 ? <span className="rail-badge" aria-label={`${unread} unread messages`}>{unread > 99 ? "99+" : unread}</span> : null;
  const company = useCompany();
  useAppSettings();
  const logo = logoUrl(company);
  const initials = me ? me.displayName.split(/\s+/).map((w) => w[0]).slice(0, 2).join("").toUpperCase() : "";
  const nav = menuStations();

  return (
    <div className="app">
      <div className="rail no-print">
        <Link to="/" className="logo" aria-label="TORQ'D home">{logo ? <img className="company-logo" src={logo} alt={company.name ?? "Company logo"} /> : <><span className="stamp">T</span><span className="word">TORQ'D</span></>}</Link>
        <nav className="stations" aria-label="Stations">
          {nav.filter((s) => !s.needs || can(s.needs)).map((s) => <Link key={s.path} to={s.path} className={isOn(s.path, location.pathname) ? "on" : ""}>{s.label}{badge(s.path)}</Link>)}
          {showAdmin && <Link to="/admin" className={location.pathname.startsWith("/admin") ? "on" : ""}>Admin</Link>}
        </nav>
        <SearchBar />
        <div className="me-wrap">
          <button className="me" onClick={() => setMenu((m) => !m)} aria-label="Account">{initials}</button>
          {menu && (
            <div className="me-menu" onMouseLeave={() => setMenu(false)}>
              <div className="me-name">{me?.displayName}<small>{me?.email}</small></div>
              <button onClick={async () => { await signOut(); navigate("/"); }}>Sign out</button>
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

      <nav className="dock no-print" aria-label="Stations">
        {nav.filter((s) => ["/", "/work-orders", "/files", "/messages"].includes(s.path)).map((s) => (
          <Link key={s.path} to={s.path} className={isOn(s.path, location.pathname) ? "on" : ""}>{s.label}{badge(s.path)}</Link>
        ))}
        <button onClick={() => setMore((m) => !m)} className={more ? "on" : ""}>More</button>
        {more && (
          <div className="dock-more" onClick={() => setMore(false)}>
            {nav.filter((s) => !["/", "/work-orders", "/files", "/messages"].includes(s.path) && (!s.needs || can(s.needs))).map((s) => <Link key={s.path} to={s.path}>{s.label}</Link>)}
            {showAdmin && <Link to="/admin">Admin</Link>}
          </div>
        )}
      </nav>
      <AskButton />
    </div>
  );
}
