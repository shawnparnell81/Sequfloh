import appSource from "../App.tsx?raw";

export type ModuleId = "shop" | "quality" | "engineering" | "documents" | "reports" | "admin";
export type RouteHome = ModuleId | "messages" | "hidden" | "print" | "public" | "account";

export type ModulePage = {
  path: string;
  label: string;
  /** Name in Ctrl+K. The menu uses label. */
  title?: string;
  words?: string;
  /** The person needs one of these. Omit when every signed-in person can open the page. */
  needs?: string[];
  matches: (pathname: string, search: string) => boolean;
};

type ModuleDef = {
  id: ModuleId;
  label: string;
  /** Stable path stored in torqd.menuOrder.<userId>. Shop Floor is /. */
  path: string;
  pages: ModulePage[];
};

const AUDITS = "/m/audits";

function searchOf(search: string): URLSearchParams {
  return new URLSearchParams(search.startsWith("?") ? search.slice(1) : search);
}

function under(prefix: string): (pathname: string) => boolean {
  return (pathname) => pathname === prefix || pathname.startsWith(prefix + "/");
}

function blankForm(pathname: string): boolean {
  if (pathname === "/forms") return true;
  const m = /^\/forms\/([^/]+)$/.exec(pathname);
  return !!m && !["filled", "built", "records", "assign"].includes(m[1]);
}

function filledForms(pathname: string, search: string, validation: boolean): boolean {
  if (!under("/forms/filled")(pathname)) return false;
  return (searchOf(search).get("kind") === "validation") === validation;
}

/** Paths App.tsx registers, taken from the source so a new route is noticed. */
export function pathsFromSource(source: string): string[] {
  const paths = [...source.matchAll(/path="([^"]+)"/g)].map((m) => m[1]).filter((p) => p !== "*");
  return [...new Set(paths)];
}

export const registeredPaths = pathsFromSource(appSource);

/** Audits (/m/audits) is a Quality page once App.tsx registers that route. */
export function auditsRouteRegistered(paths: readonly string[] = registeredPaths): boolean {
  return paths.some((p) => p === AUDITS || p.startsWith(AUDITS + "/"));
}

const MODULES: ModuleDef[] = [
  {
    id: "shop",
    label: "Shop Floor",
    path: "/",
    pages: [
      { path: "/", label: "Floor", title: "Shop Floor", needs: ["wo.view"], matches: (p) => p === "/" },
      { path: "/my-day", label: "My Day", matches: under("/my-day") },
      { path: "/work-orders", label: "Work Orders", needs: ["wo.view"], matches: under("/work-orders") },
      { path: "/m/repair", label: "Repair", needs: ["wo.view"], matches: under("/m/repair") },
      { path: "/projects", label: "Projects", needs: ["projects.view"], matches: under("/projects") },
      { path: "/time", label: "Time", matches: under("/time") },
    ],
  },
  {
    id: "quality",
    label: "Quality",
    path: "/quality",
    pages: [
      { path: "/quality", label: "Quality Dashboard", needs: ["ncr.view", "inspections.view", "wo.view"], matches: under("/quality") },
      { path: "/m/inspection", label: "Inspection", needs: ["inspections.view"], words: "aql sampling", matches: under("/m/inspection") },
      { path: "/m/fai", label: "FAI", needs: ["wo.view"], matches: under("/m/fai") },
      { path: "/forms/filled?kind=validation", label: "Validation", title: "Validation", needs: ["forms.view"], words: "validation forms filled", matches: (p, s) => filledForms(p, s, true) },
      { path: "/m/ncr", label: "NCR", needs: ["ncr.view"], matches: under("/m/ncr") },
      { path: "/m/capa", label: "CAPA / 8D", title: "CAPA / 8D", needs: ["capa.view"], words: "capa 8d", matches: under("/m/capa") },
      { path: "/m/complaints", label: "Complaints", title: "Customer Complaints", needs: ["complaints.view"], words: "complaints", matches: under("/m/complaints") },
      { path: "/m/suppliers", label: "Suppliers", title: "Supplier Quality", needs: ["suppliers.view"], words: "suppliers scars", matches: (p) => under("/m/suppliers")(p) || under("/m/scars")(p) },
      { path: "/engineering/calibration", label: "Calibration", needs: ["engineering.view"], words: "gauges gages cal", matches: under("/engineering/calibration") },
      { path: AUDITS, label: "Audits", needs: ["forms.view", "forms.fill", "forms.manage"], words: "audit", matches: under(AUDITS) },
    ],
  },
  {
    id: "engineering",
    label: "Engineering",
    path: "/engineering",
    pages: [
      { path: "/engineering", label: "Part Master", needs: ["engineering.view"], words: "engineering parts pm", matches: (p) => p === "/engineering" || under("/engineering/parts")(p) },
      { path: "/engineering/drawings", label: "Drawings", needs: ["engineering.view"], words: "dwg prints", matches: under("/engineering/drawings") },
      { path: "/engineering/history", label: "Revision history", needs: ["engineering.view"], words: "revisions changes", matches: under("/engineering/history") },
      { path: "/engineering/wi", label: "Work instructions", needs: ["engineering.view"], words: "wi", matches: under("/engineering/wi") },
      { path: "/engineering/lines", label: "Product lines", needs: ["engineering.view", "lines.manage"], matches: under("/engineering/lines") },
      { path: "/m/development", label: "Development", matches: under("/m/development") },
      { path: "/m/apqp", label: "APQP", needs: ["planning.view"], words: "planning product", matches: under("/m/apqp") },
      { path: "/m/ppap", label: "PPAP", needs: ["planning.view"], matches: under("/m/ppap") },
      { path: "/m/pfmea", label: "PFMEA", needs: ["planning.view"], words: "fmea", matches: under("/m/pfmea") },
      { path: "/m/control-plans", label: "Control Plans", needs: ["planning.view"], words: "control plan", matches: under("/m/control-plans") },
    ],
  },
  {
    id: "documents",
    label: "Documents",
    path: "/files",
    pages: [
      { path: "/files", label: "Files", needs: ["files.view"], matches: under("/files") },
      { path: "/engineering/procedures", label: "Procedures", needs: ["engineering.view"], words: "sop", matches: under("/engineering/procedures") },
      { path: "/engineering/master-documents", label: "Master Documents", needs: ["engineering.view"], matches: under("/engineering/master-documents") },
      { path: "/forms", label: "Blank forms", needs: ["forms.view"], words: "forms library blanks", matches: blankForm },
      { path: "/forms/filled", label: "Filled forms", needs: ["forms.view"], words: "completed forms", matches: (p, s) => filledForms(p, s, false) },
      { path: "/forms/built", label: "Built forms", needs: ["forms.view"], words: "designer", matches: (p) => under("/forms/built")(p) && p !== "/forms/built/library" && !p.startsWith("/forms/built/library/") },
      { path: "/forms/built/library", label: "Template library", needs: ["forms.manage"], matches: under("/forms/built/library") },
      { path: "/forms/records", label: "Records", needs: ["forms.view"], words: "entries form records", matches: under("/forms/records") },
      { path: "/forms/assign", label: "Product-line assignments", needs: ["forms.view", "forms.assign"], matches: under("/forms/assign") },
    ],
  },
  {
    id: "reports",
    label: "Reports",
    path: "/reports",
    pages: [
      { path: "/reports", label: "Chargebacks", title: "Chargebacks", needs: ["chargebacks.view"], matches: (p) => p === "/reports" || under("/reports/chargebacks")(p) },
      { path: "/reports/monthly", label: "Monthly", title: "Monthly reports", needs: ["reports.view"], matches: under("/reports/monthly") },
      { path: "/reports/time", label: "Time", title: "Time reports", needs: ["reports.view"], words: "hours labor", matches: under("/reports/time") },
      { path: "/reports/work-orders", label: "Work orders", title: "Work order reports", needs: ["reports.view"], matches: under("/reports/work-orders") },
      { path: "/reports/quality", label: "Monthly quality", title: "Monthly quality reports", needs: ["reports.view"], matches: under("/reports/quality") },
    ],
  },
  { id: "admin", label: "Admin", path: "/admin", pages: [] },
];

const MODULE_IDS = new Set<ModuleId>(MODULES.map((m) => m.id));

const RULES: [string, RouteHome][] = [
  ["/engineering/calibration", "quality"],
  ["/engineering/procedures", "documents"],
  ["/engineering/master-documents", "documents"],
  ["/engineering", "engineering"],
  ["/forms", "documents"],
  ["/files", "documents"],
  ["/reports", "reports"],
  ["/m/audits", "quality"],
  ["/m/inspection", "quality"],
  ["/m/fai", "quality"],
  ["/m/ncr", "quality"],
  ["/m/capa", "quality"],
  ["/m/complaints", "quality"],
  ["/m/suppliers", "quality"],
  ["/m/scars", "quality"],
  ["/quality", "quality"],
  ["/m/repair", "shop"],
  ["/m/development", "engineering"],
  ["/m/apqp", "engineering"],
  ["/m/ppap", "engineering"],
  ["/m/pfmea", "engineering"],
  ["/m/control-plans", "engineering"],
  ["/work-orders", "shop"],
  ["/my-day", "shop"],
  ["/projects", "shop"],
  ["/time", "shop"],
  ["/admin", "admin"],
];

/** One home for a route pattern or a real address. Longer prefixes win, so calibration is Quality and not Engineering. */
export function homeForPath(path: string): RouteHome | null {
  if (!path || path === "*") return null;
  if (path === "/") return "shop";
  if (path.startsWith("/view/")) return "print";
  if (path.startsWith("/invite/") || path.startsWith("/share/")) return "public";
  if (path === "/inspections" || path.startsWith("/inspections/")) return "hidden";
  if (path === "/messages" || path.startsWith("/messages/")) return "messages";
  if (path === "/me" || path.startsWith("/me/")) return "account";
  let best: { len: number; home: RouteHome } | null = null;
  for (const [prefix, home] of RULES) {
    if (path !== prefix && !path.startsWith(prefix + "/")) continue;
    if (!best || prefix.length > best.len) best = { len: prefix.length, home };
  }
  return best?.home ?? null;
}

export function allowed(needs: string[] | undefined, can: (perm: string) => boolean): boolean {
  return !needs?.length || needs.some(can);
}

function livePages(mod: ModuleDef, paths: readonly string[]): ModulePage[] {
  const audits = auditsRouteRegistered(paths);
  return mod.pages.filter((p) => p.path !== AUDITS || audits);
}

function pageAt(pathname: string, search: string, paths: readonly string[]): { mod: ModuleDef; page: ModulePage } | null {
  const hits: { mod: ModuleDef; page: ModulePage }[] = [];
  for (const mod of MODULES) {
    for (const page of livePages(mod, paths)) {
      if (page.matches(pathname, search)) hits.push({ mod, page });
    }
  }
  hits.sort((a, b) => b.page.path.length - a.page.path.length);
  return hits[0] ?? null;
}

export function moduleForLocation(pathname: string, search = "", paths: readonly string[] = registeredPaths): ModuleId | null {
  const hit = pageAt(pathname, search, paths);
  if (hit) return hit.mod.id;
  const home = homeForPath(pathname);
  return home && MODULE_IDS.has(home as ModuleId) ? home as ModuleId : null;
}

const SAVED_TO_MODULE = new Map<string, ModuleId>();
for (const mod of MODULES) {
  SAVED_TO_MODULE.set(mod.path, mod.id);
  for (const page of mod.pages) SAVED_TO_MODULE.set(page.path.split("?")[0], mod.id);
}
SAVED_TO_MODULE.set("/m/scars", "quality");
SAVED_TO_MODULE.set("/m/ppap", "engineering");
SAVED_TO_MODULE.set("/m/pfmea", "engineering");
SAVED_TO_MODULE.set("/m/control-plans", "engineering");

/** Old menu paths and module paths both count. Messages and the hidden Inspections item do not. */
export function moduleIdForSavedPath(path: string): ModuleId | null {
  return SAVED_TO_MODULE.get(path.split("?")[0]) ?? null;
}

/**
 * Saved orders are route paths. Map each path to its module, keep the first time that module appears,
 * then add any missing modules in the usual order.
 */
export function migrateMenuOrder(saved: string[] | null, visibleModulePaths: string[]): string[] {
  if (!saved?.length) return visibleModulePaths.slice();
  const seen = new Set<string>();
  const out: string[] = [];
  for (const path of saved) {
    const id = moduleIdForSavedPath(path);
    if (!id) continue;
    const stable = MODULES.find((m) => m.id === id)!.path;
    if (!visibleModulePaths.includes(stable) || seen.has(stable)) continue;
    seen.add(stable);
    out.push(stable);
  }
  for (const path of visibleModulePaths) if (!seen.has(path)) out.push(path);
  return out;
}

export type BarPage = { path: string; label: string; on: boolean };
export type BarModule = { id: ModuleId; label: string; path: string; landing: string; on: boolean; pages: BarPage[] };

/** Modules this person can open, in their saved order, Shop Floor first unless they moved it. */
function orderedPages<T extends { path: string }>(pages: T[], order: string[] | null | undefined): T[] {
  if (!order?.length) return pages;
  const rank = new Map(order.map((p, i) => [p, i]));
  return pages.slice().sort((a, b) => (rank.get(a.path) ?? 1e9) - (rank.get(b.path) ?? 1e9));
}

export function moduleBar(can: (perm: string) => boolean, includeAdmin: boolean, saved: string[] | null, pathname = "/", search = "", paths: readonly string[] = registeredPaths, pageOrder: Record<string, string[]> | null = null): BarModule[] {
  const activeId = moduleForLocation(pathname, search, paths);
  const hit = pageAt(pathname, search, paths);
  const visible: BarModule[] = [];
  for (const mod of MODULES) {
    if (mod.id === "admin") {
      if (!includeAdmin) continue;
      visible.push({ id: mod.id, label: mod.label, path: mod.path, landing: mod.path, on: activeId === mod.id, pages: [] });
      continue;
    }
    const pages = orderedPages(livePages(mod, paths).filter((p) => allowed(p.needs, can)), pageOrder?.[mod.id]);
    if (!pages.length) continue;
    const home = pages.find((p) => p.path.split("?")[0] === mod.path);
    visible.push({
      id: mod.id,
      label: mod.label,
      path: mod.path,
      landing: (home ?? pages[0]).path,
      on: activeId === mod.id,
      pages: pages.map((p) => ({ path: p.path, label: p.label, on: hit?.page.path === p.path && hit.mod.id === mod.id })),
    });
  }
  const order = migrateMenuOrder(saved, visible.map((m) => m.path));
  const byPath = new Map(visible.map((m) => [m.path, m]));
  return order.map((p) => byPath.get(p)!);
}

export type SearchPage = { path: string; label: string; group: string; perms?: string[]; words?: string };

/** Ctrl+K screens in module order. A page's search name stays the longer title when it has one. */
export function searchPages(paths: readonly string[] = registeredPaths): SearchPage[] {
  const out: SearchPage[] = [];
  for (const mod of MODULES) {
    for (const page of livePages(mod, paths)) {
      const label = page.title ?? page.label;
      const words = [page.words, page.label !== label ? page.label : ""].filter(Boolean).join(" ");
      out.push({ path: page.path, label, group: mod.label, perms: page.needs, words: words || undefined });
    }
  }
  return out;
}

export const MESSAGES = { path: "/messages", label: "Messages", needs: ["messages.use"] };

export function showMessages(can: (perm: string) => boolean): boolean {
  return allowed(MESSAGES.needs, can);
}
