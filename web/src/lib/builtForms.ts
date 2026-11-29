/** Forms built in TORQ'D: the definition the designer edits and the fill screen renders. */
export type Cond = { field: string; operator: string; value?: string | null };
export type FieldDef = {
  key: string; label: string; type: string; required?: boolean; options?: string[] | null; min?: number | null; max?: number | null; unit?: string | null;
  formula?: string | null; section?: string | null; visibleWhen?: Cond | null; requiredWhen?: Cond | null; help?: string | null; prefill?: string | null;
  width?: number | null; decimals?: number | null; resultLabels?: string[] | null; placeholder?: string | null; maxLength?: number | null;
};
export type TableDef = {
  key: string; title: string; section?: string | null; instructions?: string | null; columns: FieldDef[]; fixedRows?: string[] | null; minRows?: number; maxRows?: number;
  totals?: { column: string; function: string; label?: string | null }[] | null; headerGroups?: { label: string; span: number }[] | null; visibleWhen?: Cond | null;
};
export type SectionDef = { key: string; title: string; parent?: string | null; instructions?: string | null; columns?: number; repeatable?: boolean; repeatLabel?: string | null; minRepeat?: number | null; maxRepeat?: number | null; visibleWhen?: Cond | null; style?: string | null };
export type SignatureDef = { key: string; label: string; role: string; meaning: string; section?: string | null; order?: number; required?: boolean; distinctFrom?: string[] | null };
export type FormDef = { schemaVersion: number; page?: { size?: string; orientation?: string; confidentiality?: string }; sections: SectionDef[]; fields: FieldDef[]; tables: TableDef[]; signatures: SignatureDef[]; rules?: unknown[] };

export type DesignRow = {
  id: string; documentId: string | null; title: string; category: string | null; status: string; rev: string | null; currentVersion: number;
  releasedAt: string | null; approvedByName: string | null; libraryKey: string | null; updatedAt: string; entries: number;
};
export type EntryRow = {
  id: string; recordNo: string; reference: string | null; status: string; designId: string; title: string; documentId: string; rev: string;
  workOrder: string | null; part: string | null; createdAt: string; createdByName: string | null; updatedAt: string; updatedByName: string | null;
};
export type DesignVersion = { number: number; documentId: string; rev: string; title: string; changeDescription: string; releasedAt: string; approvedByName: string };
export type DesignDetail = {
  design: DesignRow & { description: string | null; recordPrefix: string | null; createdAt: string; createdByName: string | null; updatedByName: string | null };
  definition: FormDef; draftChanged: boolean; versions: DesignVersion[]; entries: EntryRow[];
};
export type Signature = { blockKey: string; label: string; meaning: string; signedByName: string; signedAt: string };
export type EntryDetail = {
  entry: { id: string; recordNo: string; reference: string | null; status: string; designId: string; createdAt: string; createdByName: string | null; updatedAt: string; updatedByName: string | null; submittedAt: string | null; submittedByName: string | null; signedOffAt: string | null };
  header: { documentId: string; rev: string; title: string; date: string; approvedBy: string; version: number };
  definition: FormDef; values: Record<string, string | null>; signatures: Signature[];
  revisionHistory: { rev: string; releasedAt: string; changeDescription: string; approvedByName: string }[];
  events: { at: string; userName: string | null; action: string; detail: string | null }[];
  workOrder: { id: string; number: string; title: string } | null; part: { id: string; number: string } | null; drawing: { id: string; number: string } | null;
};

/** Field types offered in the designer, in plain words. */
export const FIELD_TYPES: [string, string][] = [
  ["text", "Short text"], ["longtext", "Paragraph"], ["number", "Number"], ["integer", "Whole number"], ["measurement", "Measurement"], ["currency", "Money"],
  ["percent", "Percent"], ["date", "Date"], ["time", "Time"], ["datetime", "Date and time"], ["boolean", "Yes / No"], ["passfail", "Pass / Fail / N/A"],
  ["choice", "Pick one (list)"], ["radio", "Pick one (buttons)"], ["multichoice", "Pick several"], ["calc", "Calculated"], ["user", "Person"], ["part", "Part number"],
  ["customer", "Customer"], ["product", "Product line"], ["supplier", "Supplier"], ["equipment", "Equipment / gauge"], ["site", "Site"], ["department", "Department"],
  ["record", "Related record"], ["email", "Email"], ["url", "Web address"], ["attachment", "Attachment"], ["photo", "Photo"], ["instruction", "Instruction text"],
];
export const typeLabel = (t: string) => FIELD_TYPES.find(([k]) => k === t)?.[1] ?? t;
export const SIGN_ROLES = ["prepared", "performed", "reviewed", "verified", "approved", "witness", "customer", "supplier"];
export const needsOptions = (t: string) => t === "choice" || t === "radio" || t === "multichoice";
export const statusTone = (s: string) => (s === "Signed off" || s === "Released" ? "ok" : s === "Submitted" ? "warn" : s === "Retired" ? "muted" : "draft");

/** A key made from a label that isn't used yet (lowercase letters, digits and underscores). */
export function newKey(label: string, taken: Set<string>, prefix = "f"): string {
  let base = label.toLowerCase().replace(/[^a-z0-9]+/g, "_").replace(/^_+|_+$/g, "").slice(0, 40);
  if (!/^[a-z]/.test(base)) base = `${prefix}_${base}`.replace(/_+$/, "");
  let k = base || prefix, n = 2;
  while (taken.has(k)) k = `${base}_${n++}`;
  return k;
}
export function allKeys(d: FormDef): Set<string> {
  return new Set([...d.fields.map((f) => f.key), ...d.tables.map((t) => t.key), ...d.sections.map((s) => s.key), ...d.signatures.map((s) => s.key)]);
}

/** Show-when conditions, worked out on screen the same way the server does when saving. */
export function matches(c: Cond | null | undefined, values: Record<string, string | null | undefined>): boolean {
  if (!c) return true;
  const raw = values[c.field];
  const v = raw == null ? null : String(raw);
  const want = (c.value ?? "").trim();
  const eq = (a: string, b: string) => a.toLowerCase() === b.toLowerCase();
  const cmp = () => {
    if (v == null) return null;
    const a = Number(v), b = Number(want);
    if (v.trim() !== "" && want !== "" && !Number.isNaN(a) && !Number.isNaN(b)) return a === b ? 0 : a < b ? -1 : 1;
    return v.toLowerCase().localeCompare(want.toLowerCase());
  };
  const c0 = cmp();
  switch (c.operator) {
    case "equals": return v != null && eq(v, want);
    case "notEquals": return v == null || !eq(v, want);
    case "greaterThan": return c0 != null && c0 > 0;
    case "greaterOrEqual": return c0 != null && c0 >= 0;
    case "lessThan": return c0 != null && c0 < 0;
    case "lessOrEqual": return c0 != null && c0 <= 0;
    case "contains": return v != null && v.toLowerCase().includes(want.toLowerCase());
    case "in": return v != null && want.split(",").map((x) => x.trim()).filter(Boolean).some((x) => eq(v, x));
    case "isEmpty": return !v;
    case "isNotEmpty": return !!v;
    default: return false;
  }
}
export const OPERATORS: [string, string][] = [["equals", "is"], ["notEquals", "is not"], ["in", "is one of"], ["contains", "contains"], ["greaterThan", "is more than"], ["lessThan", "is less than"], ["isEmpty", "is blank"], ["isNotEmpty", "is filled in"]];

export type Row = Record<string, string | null>;
export function rowsOf(json: string | null | undefined): Row[] {
  if (!json) return [];
  // The server saves tables as {"rows":[...]} with totals beside them; a bare array is accepted too.
  try { const r = JSON.parse(json); const a = Array.isArray(r) ? r : r && Array.isArray(r.rows) ? r.rows : []; return a; } catch { return []; }
}

/** Shows a stored value the way people read it: dates as MM/DD/YYYY, yes/no, pass/fail. */
export function showValue(f: FieldDef, v: string | null | undefined): string {
  if (v == null || v === "") return "";
  if (f.type === "date" && /^\d{4}-\d{2}-\d{2}$/.test(v)) { const [y, m, d] = v.split("-"); return `${m}/${d}/${y}`; }
  if (f.type === "boolean") return v === "true" ? "Yes" : v === "false" ? "No" : v;
  if (f.type === "passfail") return v === "pass" ? "PASS" : v === "fail" ? "FAIL" : v === "na" ? "N/A" : v;
  if (f.type === "multichoice") { try { return (JSON.parse(v) as string[]).join(", "); } catch { return v; } }
  if (f.type === "attachment" || f.type === "photo") { try { const n = (JSON.parse(v) as string[]).length; return `${n} file${n === 1 ? "" : "s"}`; } catch { return v; } }
  return v;
}

export type LibraryCategory = { code: string; name: string; description: string; count: number };
export type LibraryRow = { key: string; title: string; category: string; purpose: string; fieldCount: number; tags: string[] };
export type LibraryIndex = { version: string; categories: LibraryCategory[]; templates: LibraryRow[] };
export type LibraryDetail = { key: string; title: string; category: string; categoryName: string; purpose: string; scope: string; instructions: string; fieldCount: number; definition: FormDef };

/** The single sign-off used when a form has no required signature lines (matches the server's CompletedBlock). */
export const COMPLETED_KEY = "__completed";
export const COMPLETED_BLOCK = { key: COMPLETED_KEY, label: "Completed by", meaning: "Completed" };
