/**
 * Which blank form belongs on which tab. A match uses the form's kind when that kind
 * already has one tab, and otherwise the title, file name and category. A form that
 * fits two different tabs, or two different sections of one tab, is left unmatched.
 */

export type BlankRef = { title: string; fileName: string; category?: string | null; kind: string };

export type BlankMatch =
  | { status: "match"; tab: string; section: string }
  | { status: "unclear"; tabs: string[] }
  | { status: "none" };

type Hit = { tab: string; section: string; specific: boolean };

const KIND: Record<string, Hit | null> = {
  validation: { tab: "validation", section: "Validation", specific: true },
  fai: { tab: "fai", section: "FAI", specific: true },
  development: { tab: "development", section: "Development", specific: true },
  supplier: { tab: "suppliers", section: "Supplier", specific: false },
  "salt-spray": null,
  general: null,
};

/** More specific sections win over a general one on the same tab (SCAR over Supplier). Two specifics on one tab stay unclear. */
const RULES: { re: RegExp; tab: string; section: string; specific: boolean }[] = [
  { re: /\bscar\b|\bsupplier corrective action\b/, tab: "suppliers", section: "SCAR", specific: true },
  { re: /\bsuppliers?\b/, tab: "suppliers", section: "Supplier", specific: false },
  { re: /\bncr\b|\bnonconformances?\b|\bnon conformances?\b|\bnonconformity\b|\bnon conformity\b/, tab: "ncr", section: "NCR", specific: true },
  { re: /\b8d\b|\b8 d\b|\bg8d\b|\beight disciplines?\b/, tab: "ncr", section: "8D", specific: true },
  { re: /\bcapa\b/, tab: "capa", section: "CAPA", specific: true },
  { re: /\bfai\b|\bfirst article\b/, tab: "fai", section: "FAI", specific: true },
  { re: /\baudits?\b/, tab: "audits", section: "Audit", specific: true },
  { re: /\bwork instructions?\b|\bwi\b/, tab: "wi", section: "Work instruction", specific: true },
  { re: /\bcalibrations?\b/, tab: "calibration", section: "Calibration", specific: true },
  { re: /\bppap\b/, tab: "ppap", section: "PPAP", specific: true },
  { re: /\bapqp\b/, tab: "apqp", section: "APQP", specific: true },
  { re: /\bpfmea\b|\bfmea\b/, tab: "pfmea", section: "PFMEA", specific: true },
  { re: /\bcontrol plans?\b/, tab: "control-plans", section: "Control plan", specific: true },
  { re: /\bcomplaints?\b/, tab: "complaints", section: "Complaint", specific: true },
  { re: /\binspections?\b|\baql\b/, tab: "inspection", section: "Inspection", specific: true },
  { re: /\brepairs?\b/, tab: "repair", section: "Repair", specific: true },
  { re: /\bdrawings?\b/, tab: "drawings", section: "Drawing", specific: true },
  { re: /\bprocedures?\b|\bsop\b/, tab: "procedures", section: "Procedure", specific: true },
  { re: /\bdevelopment\b/, tab: "development", section: "Development", specific: true },
  { re: /\bvalidation\b/, tab: "validation", section: "Validation", specific: true },
];

const SECTION_ORDER: Record<string, string[]> = {
  ncr: ["NCR", "8D"],
  suppliers: ["SCAR", "Supplier"],
};

function norm(value: string): string {
  return value.toLowerCase().replace(/['’]/g, "").replace(/[^a-z0-9]+/g, " ").trim();
}

function stem(fileName: string): string {
  const i = fileName.lastIndexOf(".");
  return i <= 0 ? fileName : fileName.slice(0, i);
}

function textOf(form: BlankRef): string {
  return norm(`${form.title} ${stem(form.fileName)} ${form.category ?? ""}`);
}

function hitsFrom(text: string): Hit[] {
  if (!text) return [];
  return RULES.filter((r) => r.re.test(text)).map((r) => ({ tab: r.tab, section: r.section, specific: r.specific }));
}

function decide(hits: Hit[]): BlankMatch {
  if (hits.length === 0) return { status: "none" };
  const tabs = [...new Set(hits.map((h) => h.tab))];
  if (tabs.length > 1) return { status: "unclear", tabs };
  const specific = new Map<string, boolean>();
  for (const h of hits) specific.set(h.section, (specific.get(h.section) ?? false) || h.specific);
  if (specific.size === 1) return { status: "match", tab: tabs[0], section: [...specific.keys()][0] };
  const named = [...specific.entries()].filter(([, on]) => on).map(([section]) => section);
  if (named.length === 1) return { status: "match", tab: tabs[0], section: named[0] };
  return { status: "unclear", tabs };
}

/** Salt-spray blanks have no tab of their own, so a word in the title does not move them. */
export function matchBlank(form: BlankRef): BlankMatch {
  if (form.kind === "salt-spray") return { status: "none" };
  const kind = KIND[form.kind];
  const tokens = hitsFrom(textOf(form));
  if (kind) return decide([kind, ...tokens.filter((t) => t.tab === kind.tab)]);
  return decide(tokens);
}

export function tabShows(tab: string, pathname: string, search: string): boolean {
  const kind = new URLSearchParams(search.startsWith("?") ? search.slice(1) : search).get("kind") ?? "";
  if (tab === "validation") return pathname === "/forms/filled" && kind === "validation";
  if (tab === "ncr") return pathname === "/m/ncr" || pathname === "/m/ncr/8d";
  if (tab === "suppliers") return pathname === "/m/suppliers" || pathname === "/m/scars";
  const path: Record<string, string> = {
    fai: "/m/fai",
    audits: "/m/audits",
    wi: "/engineering/wi",
    capa: "/m/capa",
    complaints: "/m/complaints",
    calibration: "/engineering/calibration",
    ppap: "/m/ppap",
    apqp: "/m/apqp",
    pfmea: "/m/pfmea",
    "control-plans": "/m/control-plans",
    development: "/m/development",
    procedures: "/engineering/procedures",
    inspection: "/m/inspection",
    repair: "/m/repair",
    drawings: "/engineering/drawings",
  };
  return path[tab] === pathname;
}

export function pageCanShowForms(pathname: string, search: string): boolean {
  return ["validation", "ncr", "suppliers", "fai", "audits", "wi", "capa", "complaints", "calibration", "ppap", "apqp", "pfmea", "control-plans", "development", "procedures", "inspection", "repair", "drawings"]
    .some((tab) => tabShows(tab, pathname, search));
}

export function sectionsOnPage<T extends BlankRef>(forms: T[], pathname: string, search: string): { section: string; forms: T[] }[] {
  const groups = new Map<string, T[]>();
  let tab = "";
  for (const form of forms) {
    const match = matchBlank(form);
    if (match.status !== "match" || !tabShows(match.tab, pathname, search)) continue;
    tab = match.tab;
    groups.set(match.section, [...(groups.get(match.section) ?? []), form]);
  }
  const order = SECTION_ORDER[tab] ?? [];
  return [...groups.keys()].sort((a, b) => {
    const ia = order.indexOf(a);
    const ib = order.indexOf(b);
    if (ia >= 0 || ib >= 0) return (ia < 0 ? 99 : ia) - (ib < 0 ? 99 : ib);
    return a.localeCompare(b);
  }).map((section) => ({ section, forms: groups.get(section)! }));
}
