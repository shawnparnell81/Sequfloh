// Open-page tabs. Always on: there is no setting that turns them off.
import { homeForPath, type ModuleId } from "./modules";

export type PageTab = { path: string; title: string };
export type SectionId = ModuleId | "messages" | "account";
export type SectionTab = { id: SectionId; pages: PageTab[]; active: string };
export type TabsState = { sections: SectionTab[]; active: SectionId | "" };

export const MAX_TABS = 12;
export const STORAGE_KEY = "torqd.tabs";

/** Usual top-bar order. A person's own order is applied when the strip is drawn. */
export const SECTION_ORDER: SectionId[] = ["shop", "quality", "engineering", "documents", "reports", "admin", "messages", "account"];

const SECTION_LABEL: Record<SectionId, string> = {
  shop: "Shop Floor",
  quality: "Quality",
  engineering: "Engineering",
  documents: "Documents",
  reports: "Reports",
  admin: "Admin",
  messages: "Messages",
  account: "My settings",
};

export const emptyTabs: TabsState = { sections: [], active: "" };

export function sectionLabel(id: SectionId): string {
  return SECTION_LABEL[id];
}

/**
 * /admin is not a page. AdminHome replaces it at once with the first admin page (Users, for someone who can open Users).
 * Keeping it as its own tab is why Users could not be closed: closing Users sent you back to /admin, and /admin opened Users again.
 */
export function isRedirectOnly(path: string): boolean {
  return path.split("?")[0] === "/admin";
}

export function sectionForPath(path: string): SectionId {
  const home = homeForPath(path.split("?")[0]);
  if (home === "shop" || home === "quality" || home === "engineering" || home === "documents" || home === "reports" || home === "admin") return home;
  if (home === "messages") return "messages";
  if (home === "account") return "account";
  if (home === "hidden") return "quality";
  return "shop";
}

export function activePath(s: TabsState): string {
  const sec = s.sections.find((x) => x.id === s.active);
  return sec?.active || "";
}

/** Top-bar section link. Open inner tabs win; otherwise the section home, as before. */
export function sectionTarget(home: string, section: Pick<SectionTab, "active" | "pages"> | undefined): string {
  if (section && section.pages.some((p) => p.path === section.active)) return section.active;
  return home;
}

/** Quality's heading always opens the dashboard. Every other heading opens the last inner tab. */
export function headingTarget(id: string, home: string, section: Pick<SectionTab, "active" | "pages"> | undefined): string {
  if (id === "quality") return "/quality";
  return sectionTarget(home, section);
}

export function pageCount(s: TabsState): number {
  return s.sections.reduce((n, sec) => n + sec.pages.length, 0);
}

function displayOrder(sections: SectionTab[], order: SectionId[]): SectionId[] {
  const open = new Set(sections.map((sec) => sec.id));
  const ranked = order.filter((id) => open.has(id));
  for (const sec of sections) if (!ranked.includes(sec.id)) ranked.push(sec.id);
  return ranked;
}

export function orderSections(s: TabsState, order: SectionId[] = SECTION_ORDER): SectionTab[] {
  const rank = new Map(displayOrder(s.sections, order).map((id, i) => [id, i]));
  return s.sections.slice().sort((a, b) => (rank.get(a.id) ?? 0) - (rank.get(b.id) ?? 0));
}

export function openTab(s: TabsState, path: string, title: string): TabsState {
  if (!path.startsWith("/") || isRedirectOnly(path)) return s;
  const id = sectionForPath(path);
  const found = s.sections.find((sec) => sec.pages.some((p) => p.path === path));
  if (found) {
    return {
      active: found.id,
      sections: s.sections.map((sec) => sec.id !== found.id ? sec : {
        ...sec,
        active: path,
        pages: sec.pages.map((p) => (p.path === path && title && p.title !== title ? { ...p, title } : p)),
      }),
    };
  }
  const sections = s.sections.some((sec) => sec.id === id)
    ? s.sections.map((sec) => sec.id === id ? { ...sec, active: path, pages: [...sec.pages, { path, title }] } : sec)
    : [...s.sections, { id, active: path, pages: [{ path, title }] }];
  let state: TabsState = { sections, active: id };
  while (pageCount(state) > MAX_TABS) {
    const victim = state.sections.flatMap((sec) => sec.pages).find((p) => p.path !== path);
    if (!victim) break;
    state = closePage(state, victim.path).state;
    state = {
      active: id,
      sections: state.sections.map((sec) => sec.id === id ? { ...sec, active: path } : sec),
    };
  }
  return state;
}

export function retitleTab(s: TabsState, path: string, title: string): TabsState {
  if (!title) return s;
  return {
    ...s,
    sections: s.sections.map((sec) => ({
      ...sec,
      pages: sec.pages.map((p) => (p.path === path && p.title !== title ? { ...p, title } : p)),
    })),
  };
}

/** Closes one inner tab. A section home and a sub-page each close on their own, in either order. */
export function closePage(s: TabsState, path: string, order: SectionId[] = SECTION_ORDER): { state: TabsState; next?: string } {
  const si = s.sections.findIndex((sec) => sec.pages.some((p) => p.path === path));
  if (si < 0) return { state: s };
  const sec = s.sections[si];
  const i = sec.pages.findIndex((p) => p.path === path);
  const pages = sec.pages.filter((p) => p.path !== path);
  if (pages.length === 0) return closeSection(s, sec.id, order);
  const wasActive = sec.active === path && s.active === sec.id;
  const active = sec.active === path ? (pages[i]?.path ?? pages[i - 1].path) : sec.active;
  const state: TabsState = { active: s.active, sections: s.sections.map((x, n) => n === si ? { ...x, pages, active } : x) };
  if (!wasActive) return { state };
  return { state, next: active };
}

/** Closes a section and every inner tab in it. The neighbour is the next section in the strip. */
export function closeSection(s: TabsState, id: SectionId, order: SectionId[] = SECTION_ORDER): { state: TabsState; next?: string } {
  if (!s.sections.some((sec) => sec.id === id)) return { state: s };
  const before = displayOrder(s.sections, order);
  const sections = s.sections.filter((sec) => sec.id !== id);
  if (s.active !== id) return { state: { sections, active: s.active } };
  const i = before.indexOf(id);
  const after = displayOrder(sections, order);
  const nextId = after[i] ?? after[i - 1];
  if (!nextId) return { state: { sections, active: "" }, next: "/" };
  const nextSec = sections.find((sec) => sec.id === nextId)!;
  return { state: { sections, active: nextId }, next: nextSec.active };
}

function pagesOf(raw: unknown): PageTab[] {
  if (!Array.isArray(raw)) return [];
  return raw.filter((t): t is PageTab => !!t && typeof t.path === "string" && t.path.startsWith("/") && typeof t.title === "string" && !isRedirectOnly(t.path));
}

/** Reads the grouped layout, or an older flat tab list. The /admin bounce is not kept, so it cannot reopen Users. */
export function loadTabs(raw: string | null): TabsState {
  if (!raw) return emptyTabs;
  try {
    const v = JSON.parse(raw) as { sections?: unknown; tabs?: unknown; active?: unknown };
    if (Array.isArray(v.sections)) {
      let state = emptyTabs;
      const wanted: { id: string; active: string }[] = [];
      for (const sec of v.sections) {
        if (!sec || typeof sec !== "object") continue;
        const row = sec as { id?: unknown; active?: unknown; pages?: unknown };
        const pages = pagesOf(row.pages);
        for (const p of pages) state = openTab(state, p.path, p.title);
        if (typeof row.id === "string" && typeof row.active === "string") wanted.push({ id: row.id, active: row.active });
      }
      state = {
        ...state,
        sections: state.sections.map((sec) => {
          const w = wanted.find((x) => x.id === sec.id);
          return w && sec.pages.some((p) => p.path === w.active) ? { ...sec, active: w.active } : sec;
        }),
      };
      const active = typeof v.active === "string" ? v.active : "";
      if (active.startsWith("/")) return focusPath(state, active);
      if (state.sections.some((sec) => sec.id === active)) return { ...state, active: active as SectionId };
      return state;
    }
    if (!Array.isArray(v.tabs)) return emptyTabs;
    let state = emptyTabs;
    for (const p of pagesOf(v.tabs).slice(-MAX_TABS)) state = openTab(state, p.path, p.title);
    return typeof v.active === "string" && v.active.startsWith("/") ? focusPath(state, v.active) : state;
  } catch {
    return emptyTabs;
  }
}

function focusPath(s: TabsState, path: string): TabsState {
  const sec = s.sections.find((x) => x.pages.some((p) => p.path === path));
  if (!sec) return s;
  return {
    active: sec.id,
    sections: s.sections.map((x) => x.id === sec.id ? { ...x, active: path } : x),
  };
}

export type SavedTabs = TabsState & { savedAt: number; userId: string };

export function saveTabs(s: TabsState, userId: string, now: number): string {
  return JSON.stringify({ sections: s.sections, active: s.active, savedAt: now, userId } satisfies SavedTabs);
}

/**
 * On sign-in: the same person coming back within the Admin-set window (minutes) gets their tabs back where they left off.
 * After the window, for anyone else, or when the window is 0, the tabs are cleared (returns null).
 * An older flat list is grouped on the way in. No page is dropped except the /admin bounce.
 */
export function restoreTabs(raw: string | null, userId: string, now: number, minutes: number): TabsState | null {
  if (!raw || minutes <= 0) return null;
  try {
    const v = JSON.parse(raw) as Partial<SavedTabs> & { tabs?: unknown };
    if (v.userId !== userId || typeof v.savedAt !== "number") return null;
    if (now - v.savedAt > minutes * 60_000 || now < v.savedAt - 60_000) return null;
    const s = loadTabs(raw);
    return pageCount(s) ? s : null;
  } catch {
    return null;
  }
}

export const REMEMBER_EMAIL_KEY = "torqd.rememberEmail";
