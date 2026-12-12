import { adminPages } from "./stations";
import { searchPages } from "./modules";
import type { SearchHit } from "./api";

export type Screen = { path: string; label: string; perms?: string[]; words?: string; group?: string };

const extras: Screen[] = [
  { path: "/inspections", label: "Inspection Requests", perms: ["inspections.view"], words: "inspections", group: "Quality" },
  { path: "/work-orders/new", label: "New work order", perms: ["wo.create"], words: "create order wo add", group: "Shop Floor" },
  { path: "/projects/new", label: "New project", perms: ["projects.edit"], group: "Shop Floor" },
  { path: "/reports/chargebacks/new", label: "New chargeback", perms: ["chargebacks.edit"], words: "supplier claim", group: "Reports" },
  { path: "/messages", label: "Messages", perms: ["messages.use"], group: "Messages" },
];

/** Screens Ctrl K can open by name, grouped by module. A screen shows only when the person has one of its permissions. */
export const screens: Screen[] = [
  ...searchPages().map((p) => ({ path: p.path, label: p.label, perms: p.perms, words: p.words, group: p.group })),
  ...extras.filter((e) => !searchPages().some((p) => p.path === e.path)),
  ...adminPages.map((a) => ({ path: a.path, label: `Admin · ${a.label}`, perms: a.perms, group: "Admin" })),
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
    .map((s) => ({ kind: "page", title: s.label, detail: s.group ?? "Open screen", path: s.path, exact: false }));
}
