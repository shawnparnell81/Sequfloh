export type FormRow = {
  id: string; title: string; kind: string; category: string | null; isRetired: boolean; sortOrder: number;
  createdAt: string; createdByName: string | null; updatedAt: string; updatedByName: string | null;
  fileId: string; fileName: string; extension: string; version: number; size: number; filledCount: number; lines: string[];
};
export type FilledRow = {
  id: string; templateId: string; templateTitle: string; templateKind: string; fileId: string; fileName: string; version: number;
  workOrderId: string | null; workOrderNumber: string | null; reference: string | null; status: string; templateVersion: number; copiedFromId: string | null;
  createdAt: string; createdByName: string | null; updatedAt: string; updatedByName: string | null;
  submittedAt: string | null; submittedByName: string | null; signedOffAt: string | null; signedOffByName: string | null;
};
export type Version = { number: number; size: number; uploadedAt: string; uploadedByName: string | null; note: string | null };
export type FormDetail = { template: FormRow; description: string | null; versions: Version[]; filled: FilledRow[]; assignedLines: { id: string; name: string; assignedByName: string | null; assignedAt: string }[] };
export type FilledDetail = { filled: FilledRow; versions: Version[]; signOffNote: string | null; copiedFrom: { id: string; reference: string | null } | null; savedTo: { id: string; name: string; folderId: string | null; folderName: string | null } | null };
export type LineAssignments = { lineId: string; lineName: string; isHidden: boolean; forms: { id: string; title: string; kind: string; isRetired: boolean; assignedByName: string | null; assignedAt: string }[] };

export const FORM_KINDS: [string, string][] = [["general", "General"], ["validation", "Validation"], ["fai", "FAI"], ["development", "Development"], ["salt-spray", "Salt Spray Test Reports"], ["supplier", "Supplier Comparisons"]];
export const kindLabel = (k: string) => FORM_KINDS.find(([v]) => v === k)?.[1] ?? k;
export const assignable = (k: string) => k === "validation" || k === "fai";
export const filledTone = (s: string) => (s === "Signed off" ? "ok" : s === "Submitted" ? "warn" : "draft");

/** Groups blanks by the company's own category; uncategorized ones go last under "Other forms". */
export function byCategory(rows: FormRow[]): [string, FormRow[]][] {
  const m = new Map<string, FormRow[]>();
  rows.forEach((r) => { const k = r.category?.trim() || ""; m.set(k, [...(m.get(k) ?? []), r]); });
  return [...m].sort(([a], [b]) => (a === "" ? 1 : b === "" ? -1 : a.localeCompare(b))).map(([k, v]) => [k || "Other forms", v]);
}

/** Moves one id in front of another (drag to reorder). */
export function reorder(ids: string[], moving: string, before: string): string[] {
  if (moving === before) return ids;
  const out = ids.filter((x) => x !== moving);
  const i = out.indexOf(before);
  out.splice(i < 0 ? out.length : i, 0, moving);
  return out;
}
