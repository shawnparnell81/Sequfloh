// Open-page tabs. Always on: there is no setting that turns them off.
export type Tab = { path: string; title: string };
export type TabsState = { tabs: Tab[]; active: string };

export const MAX_TABS = 12;
export const STORAGE_KEY = "torqd.tabs";

export const emptyTabs: TabsState = { tabs: [], active: "" };

export function openTab(s: TabsState, path: string, title: string): TabsState {
  const existing = s.tabs.find((t) => t.path === path);
  if (existing) return { tabs: s.tabs, active: path };
  let tabs = [...s.tabs, { path, title }];
  while (tabs.length > MAX_TABS) {
    const drop = tabs.findIndex((t) => t.path !== path);
    tabs = tabs.filter((_, i) => i !== drop);
  }
  return { tabs, active: path };
}

export function retitleTab(s: TabsState, path: string, title: string): TabsState {
  if (!title) return s;
  return { ...s, tabs: s.tabs.map((t) => (t.path === path && t.title !== title ? { ...t, title } : t)) };
}

/** Closes a tab. When the active tab closes, `next` is the neighbour to show (or "/" when none are left). */
export function closeTab(s: TabsState, path: string): { state: TabsState; next?: string } {
  const i = s.tabs.findIndex((t) => t.path === path);
  if (i < 0) return { state: s };
  const tabs = s.tabs.filter((t) => t.path !== path);
  if (s.active !== path) return { state: { tabs, active: s.active } };
  const neighbour = tabs[i] ?? tabs[i - 1];
  const next = neighbour?.path ?? "/";
  return { state: { tabs, active: next }, next };
}

export function loadTabs(raw: string | null): TabsState {
  if (!raw) return emptyTabs;
  try {
    const v = JSON.parse(raw) as TabsState;
    if (!Array.isArray(v.tabs)) return emptyTabs;
    const tabs = v.tabs.filter((t) => typeof t?.path === "string" && t.path.startsWith("/") && typeof t.title === "string").slice(-MAX_TABS);
    return { tabs, active: typeof v.active === "string" ? v.active : "" };
  } catch {
    return emptyTabs;
  }
}
