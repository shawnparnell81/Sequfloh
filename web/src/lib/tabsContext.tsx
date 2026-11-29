import { createContext, useContext, useEffect, useMemo, useState, type ReactNode } from "react";
import { useLocation, useNavigate } from "react-router-dom";
import { closeTab, loadTabs, openTab, retitleTab, STORAGE_KEY, type TabsState } from "./tabs";
import { titleFor } from "./stations";

type TabsCtx = { state: TabsState; close: (path: string) => void; setTitle: (title: string) => void };
const Ctx = createContext<TabsCtx | null>(null);

export function TabsProvider({ children }: { children: ReactNode }) {
  const [state, setState] = useState<TabsState>(() => loadTabs(localStorage.getItem(STORAGE_KEY)));
  const location = useLocation();
  const navigate = useNavigate();
  const path = location.pathname;

  useEffect(() => setState((s) => openTab(s, path, titleFor(path))), [path]);
  useEffect(() => localStorage.setItem(STORAGE_KEY, JSON.stringify(state)), [state]);

  const value = useMemo<TabsCtx>(() => ({
    state,
    close: (p) => {
      const r = closeTab(state, p);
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
