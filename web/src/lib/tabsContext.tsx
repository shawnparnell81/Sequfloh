import { createContext, useContext, useEffect, useMemo, useRef, useState, type ReactNode } from "react";
import { useLocation, useNavigate } from "react-router-dom";
import { activePath, closePage, closeSection, emptyTabs, openTab, restoreTabs, retitleTab, saveTabs, STORAGE_KEY, type SectionId, type TabsState } from "./tabs";
import { titleFor } from "./stations";
import { api } from "./api";
import { applyDisplay, type AppValues } from "./appSettings";
import { landingPath, loadAccountPrefs } from "./userPrefs";

type TabsCtx = {
  state: TabsState;
  close: (path: string, order?: SectionId[]) => void;
  closeSection: (id: SectionId, order?: SectionId[]) => void;
  setTitle: (title: string) => void;
};
const Ctx = createContext<TabsCtx | null>(null);

/**
 * Open-page tabs. On sign-in, the same person's tabs come back where they left off if they were open within the window Admin sets
 * (default 30 minutes); otherwise every tab is cleared and they start fresh.
 */
export function TabsProvider({ userId, children }: { userId: string; children: ReactNode }) {
  const [state, setState] = useState<TabsState>(emptyTabs);
  const [ready, setReady] = useState(false);
  const location = useLocation();
  const navigate = useNavigate();
  const path = location.pathname;
  const started = useRef(false);

  useEffect(() => {
    if (started.current) return; started.current = true;
    const raw = localStorage.getItem(STORAGE_KEY);
    Promise.all([
      api<{ tabRestoreMinutes: number }>("/api/config").catch(() => ({ tabRestoreMinutes: 30 })),
      api<AppValues>("/api/settings").then(applyDisplay).catch(() => undefined),
      loadAccountPrefs(),
    ]).then(([c]) => {
      const back = restoreTabs(raw, userId, Date.now(), c.tabRestoreMinutes ?? 30);
      if (!back) localStorage.removeItem(STORAGE_KEY);
      const here = window.location.pathname;
      const start = landingPath();
      const backPath = back ? activePath(back) : "";
      if (back && here === "/" && backPath && backPath !== "/") {
        setState(back); navigate(backPath, { replace: true });
      } else if (!back && here === "/" && start && start !== "/") {
        setState(openTab(emptyTabs, start, titleFor(start)));
        navigate(start, { replace: true });
      } else {
        setState(openTab(back ?? emptyTabs, here, titleFor(here)));
      }
      setReady(true);
    });
  }, [userId, navigate]);

  useEffect(() => { if (ready) setState((s) => openTab(s, path, titleFor(path))); }, [path, ready]);
  useEffect(() => { if (ready) localStorage.setItem(STORAGE_KEY, saveTabs(state, userId, Date.now())); }, [state, ready, userId]);
  // Keep "last open" fresh while the app is open, and stamp it when the window goes away.
  useEffect(() => {
    if (!ready) return;
    const stamp = () => localStorage.setItem(STORAGE_KEY, saveTabs(state, userId, Date.now()));
    const t = setInterval(stamp, 60_000);
    window.addEventListener("pagehide", stamp);
    return () => { clearInterval(t); window.removeEventListener("pagehide", stamp); };
  }, [state, ready, userId]);

  const value = useMemo<TabsCtx>(() => ({
    state,
    close: (p, order) => {
      const r = closePage(state, p, order);
      setState(r.state);
      if (r.next) navigate(r.next);
    },
    closeSection: (id, order) => {
      const r = closeSection(state, id, order);
      setState(r.state);
      if (r.next) navigate(r.next);
    },
    setTitle: (title) => setState((s) => retitleTab(s, path, title)),
  }), [state, navigate, path]);

  return <Ctx.Provider value={value}>{children}</Ctx.Provider>;
}

export function useTabs() {
  const v = useContext(Ctx);
  if (!v) throw new Error("useTabs outside TabsProvider");
  return v;
}

/** Record pages call this so their tab shows the record's name. */
export function useTabTitle(title: string | undefined) {
  const { setTitle } = useTabs();
  useEffect(() => {
    if (title) setTitle(title);
  }, [title]);
}
