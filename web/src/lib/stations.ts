export type Station = { path: string; label: string; title: string; phase?: number; blurb: string; needs?: string | string[] };

// The station rail. Stations that are not built yet say which phase builds them and show no data.
export const stations: Station[] = [
  { path: "/quality", label: "Quality", title: "Quality Dashboard", blurb: "Open NCRs, late work, FAI results and the parts NCRs keep landing on.", needs: ["ncr.view", "inspections.view", "wo.view"] },
  { path: "/m/inspection", label: "Inspection", title: "Inspection", blurb: "Inspection requests, AQL sampling and inspection reports." },
  { path: "/m/repair", label: "Repair", title: "Repair", blurb: "Open repair work and an optional repair profile per part." },
  { path: "/m/ncr", label: "NCR", title: "NCR", blurb: "Non-conformance records and what is waiting for a decision.", needs: "ncr.view" },
  { path: "/m/capa", label: "CAPA", title: "CAPA / 8D", blurb: "Corrective and preventive actions worked as an 8D, with actions, verification and closure.", needs: "capa.view" },
  { path: "/m/complaints", label: "Complaints", title: "Customer Complaints", blurb: "Customer complaints and warranty claims, response due dates and linked CAPAs.", needs: "complaints.view" },
  { path: "/m/suppliers", label: "Suppliers", title: "Supplier Quality", blurb: "Approved supplier list, scorecards and SCARs.", needs: "suppliers.view" },
  { path: "/m/apqp", label: "Planning", title: "Product Planning", blurb: "APQP projects, PPAP submissions with the 18-element workbook, PFMEAs and control plans.", needs: "planning.view" },
  { path: "/m/fai", label: "FAI", title: "FAI", blurb: "FAI work orders. Failed results still go to engineering review." },
  { path: "/m/audits", label: "Audits", title: "Audits", blurb: "Audit forms started from the audit templates, filled in as records.", needs: ["forms.view", "forms.fill", "forms.manage"] },
  { path: "/m/development", label: "Development", title: "Development", blurb: "One packet per new part number, until it is released." },
  { path: "/my-day", label: "My Day", title: "My Day", blurb: "Your job clock, what needs you, your open orders and unread messages." },
  { path: "/", label: "Floor", title: "Shop Floor", blurb: "Every work order lands here the moment it's created, with who is on it and who closed it." },
  { path: "/work-orders", label: "Work Orders", title: "Work Orders", blurb: "Every work order type, with optional sign-off, repair parts lists and FAI links." },
  { path: "/inspections", label: "Inspections", title: "Inspection Requests", blurb: "Requests to have parts inspected, highest priority first." },
  { path: "/projects", label: "Projects", title: "Projects", blurb: "Projects roll up every work order created under them and feed chargebacks." },
  { path: "/engineering", label: "Engineering", title: "Engineering", blurb: "Part Master by product line, drawings, revisions and work instructions." },
  { path: "/files", label: "Files", title: "Files", blurb: "File Explorer-style storage. Names are always exactly what you type." },
  { path: "/forms", label: "Forms", title: "Forms", blurb: "Blank forms library, filled forms saved alongside, copy-to-reuse and product-line assignments." },
  { path: "/time", label: "Time", title: "Time", blurb: "Clocks against work orders, projects and general work." },
  { path: "/reports", label: "Reports", title: "Reports", blurb: "Chargebacks, monthly, time and work order reports." },
  { path: "/messages", label: "Messages", title: "Messages", blurb: "Direct messages and groups, with emoji and files." },
];

// The older Inspection Requests list stays at /inspections so existing links still open.
// It is not a menu item. Inspection at /m/inspection is the one in the menu.
const hiddenMenuPaths = new Set(["/inspections"]);

const frontPaths = ["/", "/my-day"];

/** Top bar items. Shop Floor (labeled Floor) is first, then My Day. The older Inspections item stays hidden. */
export function menuStations(): Station[] {
  const visible = stations.filter((s) => !hiddenMenuPaths.has(s.path));
  const front = frontPaths.map((p) => visible.find((s) => s.path === p)!);
  const rest = visible.filter((s) => !frontPaths.includes(s.path));
  return [...front, ...rest];
}

export type RailEntry = { path: string; label: string; needs?: string | string[] };

/** Usual top bar, Shop Floor first. Admin stays last when this person can open it. */
export function defaultRail(includeAdmin: boolean): RailEntry[] {
  const items: RailEntry[] = menuStations().map((s) => ({ path: s.path, label: s.label, needs: s.needs }));
  if (includeAdmin) items.push({ path: "/admin", label: "Admin" });
  return items;
}

/** Saved paths first, then any item the save does not mention, in the usual order. A hidden menu path is never shown. */
export function applyRailOrder<T extends { path: string }>(items: T[], saved: string[] | null): T[] {
  const allowed = items.filter((item) => !hiddenMenuPaths.has(item.path));
  if (!saved?.length) return allowed;
  const byPath = new Map(allowed.map((item) => [item.path, item]));
  const used = new Set<string>();
  const out: T[] = [];
  for (const path of saved) {
    if (hiddenMenuPaths.has(path) || used.has(path)) continue;
    const item = byPath.get(path);
    if (!item) continue;
    used.add(path);
    out.push(item);
  }
  for (const item of allowed) if (!used.has(item.path)) out.push(item);
  return out;
}

/** Moves one path up (-1) or down (1). The ends stay put. */
export function moveRail(paths: string[], path: string, dir: -1 | 1): string[] {
  const i = paths.indexOf(path);
  const j = i + dir;
  if (i < 0 || j < 0 || j >= paths.length) return paths;
  const next = paths.slice();
  const [item] = next.splice(i, 1);
  next.splice(j, 0, item);
  return next;
}

export function samePaths(a: string[], b: string[]): boolean {
  return a.length === b.length && a.every((p, i) => p === b[i]);
}

/** One key per person, same idea as the open tabs kept in this browser. */
export function menuOrderStorageKey(userId: string): string {
  return `torqd.menuOrder.${userId}`;
}

export function parseMenuOrder(raw: string | null): string[] | null {
  if (!raw) return null;
  try {
    const v = JSON.parse(raw) as { paths?: unknown };
    if (!Array.isArray(v.paths)) return null;
    const paths = v.paths.filter((p): p is string => typeof p === "string" && p.startsWith("/") && !hiddenMenuPaths.has(p));
    return paths.length ? paths : null;
  } catch {
    return null;
  }
}

export function serializeMenuOrder(paths: string[]): string {
  return JSON.stringify({ paths: paths.filter((p) => !hiddenMenuPaths.has(p)) });
}

export const adminPages = [
  { path: "/admin/users", label: "Users", perms: ["users.view", "users.manage"] },
  { path: "/admin/roles", label: "Roles", perms: ["roles.manage"] },
  { path: "/admin/audit", label: "Audit trail", perms: ["audit.manage"] },
  { path: "/engineering/lines", label: "Product lines", perms: ["lines.manage"] },
  { path: "/admin/customers", label: "Customers", perms: ["lines.manage"] },
  { path: "/admin/brands", label: "Brands", perms: ["lines.manage"] },
  { path: "/admin/wo-types", label: "Work order types", perms: ["wo.types"] },
  { path: "/forms/assign", label: "Product-line assignments", perms: ["forms.assign"] },
  { path: "/admin/sign-in", label: "Sign-in", perms: ["admin.signin"] },
  { path: "/admin/documents", label: "Document settings", perms: ["settings.manage"] },
  { path: "/admin/imports", label: "Imports", perms: ["settings.manage"] },
  { path: "/admin/xdrive-sync", label: "X: Drive sync", perms: ["settings.manage"] },
  { path: "/admin/netsuite", label: "NetSuite", perms: ["settings.manage", "roles.manage"] },
  { path: "/admin/company", label: "Company", perms: ["settings.manage"] },
  { path: "/admin/settings", label: "Settings", perms: ["settings.manage"] },
  { path: "/admin/dropdowns", label: "Dropdown lists", perms: ["settings.manage"] },
  { path: "/admin/sites", label: "Sites", perms: ["settings.manage", "users.manage"] },
];

export function titleFor(path: string): string {
  const s = stations.find((x) => x.path === path);
  if (s) return s.title;
  const a = adminPages.find((x) => x.path === path);
  if (a) return a.label;
  if (path === "/admin") return "Admin";
  if (path === "/engineering") return "Part Master";
  if (path.startsWith("/engineering/")) {
    const sub: Record<string, string> = { drawings: "Drawings", history: "Revision history", wi: "Work instructions", procedures: "Procedures", calibration: "Calibration", "master-documents": "Master Documents", lines: "Product lines", parts: "Part" };
    return sub[path.split("/")[2]] ?? "Engineering";
  }
  if (path === "/forms/filled") return "Filled forms";
  if (path === "/forms/assign") return "Product-line assignments";
  if (path === "/forms/assign/validation") return "Validation assignments";
  if (path === "/forms/assign/development") return "Development assignments";
  if (path.startsWith("/forms/filled/")) return "Filled form";
  if (path === "/forms/built") return "Built forms";
  if (path === "/forms/built/library") return "Template library";
  if (path.startsWith("/forms/built/")) return "Built form";
  if (path === "/forms/records") return "Records";
  if (path.startsWith("/forms/records/")) return "Record";
  if (path.startsWith("/forms/")) return "Blank form";
  if (path === "/projects/new") return "New project";
  if (path.startsWith("/projects/")) return "Project";
  if (path === "/reports/chargebacks/new") return "New chargeback";
  if (path.startsWith("/reports/chargebacks/")) return "Chargeback";
  if (path === "/reports/monthly") return "Monthly reports";
  if (path === "/reports/time") return "Time reports";
  if (path === "/reports/work-orders") return "Work order reports";
  if (path === "/reports/r/new") return "New report";
  if (path.startsWith("/reports/r/")) return "Report";
  if (path.startsWith("/messages/")) return "Conversation";
  if (path === "/work-orders/new") return "New work order";
  if (path.startsWith("/work-orders/")) return "Work order";
  if (path === "/m/inspection") return "Inspection";
  if (path === "/m/repair") return "Repair";
  if (path.startsWith("/m/repair/")) return "Repair profile";
  if (path === "/m/ncr") return "NCR";
  if (path.startsWith("/m/ncr/")) return "NCR";
  if (path === "/m/fai") return "FAI";
  if (path === "/m/audits") return "Audits";
  if (path === "/m/development") return "Development";
  if (path.startsWith("/m/development/")) return "Development packet";
  if (path.startsWith("/files/")) return path.endsWith("/edit") ? "Editor" : "Files";
  if (path.endsWith("/new")) return "New";
  return "Record";
}
