import { adminPages, stations } from "./stations";
import type { SearchHit } from "./api";

/** What the app's routes require for each top bar station (App.tsx gates the route on these). */
const stationPerms: Record<string, string[]> = {
  "/": ["wo.view"], "/work-orders": ["wo.view"], "/m/repair": ["wo.view"], "/m/fai": ["wo.view"],
  "/m/inspection": ["inspections.view"], "/inspections": ["inspections.view"], "/m/ncr": ["ncr.view"],
  "/m/audits": ["forms.view", "forms.fill", "forms.manage"],
  "/projects": ["projects.view"], "/engineering": ["engineering.view"], "/files": ["files.view"],
  "/forms": ["forms.view"], "/reports": ["chargebacks.view", "reports.view"], "/messages": ["messages.use"],
};

export type Screen = { path: string; label: string; perms?: string[]; words?: string };

/** Screens Ctrl K can open by name. A screen shows only when the person has one of its permissions. */
export const screens: Screen[] = [
  ...stations.map((s) => ({ path: s.path, label: s.title, perms: stationPerms[s.path] ?? (s.needs ? [s.needs].flat() : undefined), words: s.label })),
  { path: "/work-orders/new", label: "New work order", perms: ["wo.create"], words: "create order wo add" },
  { path: "/engineering", label: "Part Master", perms: ["engineering.view"], words: "parts pm" },
  { path: "/engineering/drawings", label: "Drawings", perms: ["engineering.view"], words: "dwg prints" },
  { path: "/engineering/history", label: "Revision history", perms: ["engineering.view"], words: "revisions changes" },
  { path: "/engineering/wi", label: "Work instructions", perms: ["engineering.view"], words: "wi" },
  { path: "/engineering/procedures", label: "Procedures", perms: ["engineering.view"], words: "sop" },
  { path: "/engineering/calibration", label: "Calibration", perms: ["engineering.view"], words: "gauges gages cal" },
  { path: "/engineering/master-documents", label: "Master Documents", perms: ["engineering.view"] },
  { path: "/forms/filled", label: "Filled forms", perms: ["forms.view"], words: "completed forms" },
  { path: "/forms/built", label: "Built forms", perms: ["forms.view"], words: "designer" },
  { path: "/forms/records", label: "Form records", perms: ["forms.view"], words: "entries" },
  { path: "/forms/built/library", label: "Template library", perms: ["forms.manage"] },
  { path: "/reports/monthly", label: "Monthly reports", perms: ["reports.view"] },
  { path: "/reports/time", label: "Time reports", perms: ["reports.view"], words: "hours labor" },
  { path: "/reports/work-orders", label: "Work order reports", perms: ["reports.view"] },
  { path: "/reports/quality", label: "Monthly quality reports", perms: ["reports.view"] },
  { path: "/reports/chargebacks/new", label: "New chargeback", perms: ["chargebacks.edit"], words: "supplier claim" },
  { path: "/projects/new", label: "New project", perms: ["projects.edit"] },
  ...adminPages.map((a) => ({ path: a.path, label: `Admin · ${a.label}`, perms: a.perms })),
];

/** Screens whose name or extra words contain every word typed, best match (name starts with the text) first. */
export function findScreens(term: string, can: (perm: string) => boolean, limit = 8): SearchHit[] {
  const words = term.toLowerCase().split(/\s+/).filter(Boolean);
  if (!words.length) return [];
  const seen = new Set<string>();
  return screens
    .filter((s) => !s.perms || s.perms.some(can))
    .filter((s) => { const hay = `${s.label} ${s.words ?? ""}`.toLowerCase(); return words.every((w) => hay.includes(w)); })
    .filter((s) => { if (seen.has(s.path)) return false; seen.add(s.path); return true; })
    .sort((a, b) => Number(!a.label.toLowerCase().startsWith(words[0])) - Number(!b.label.toLowerCase().startsWith(words[0])))
    .slice(0, limit)
    .map((s) => ({ kind: "page", title: s.label, detail: "Open screen", path: s.path, exact: false }));
}
