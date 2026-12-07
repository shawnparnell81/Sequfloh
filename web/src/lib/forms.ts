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
  lockedAt: string | null; lockedByName: string | null;
};
export type Version = { number: number; size: number; uploadedAt: string; uploadedByName: string | null; note: string | null };
export type FormDetail = { template: FormRow; description: string | null; versions: Version[]; filled: FilledRow[]; assignedLines: { id: string; name: string; assignedByName: string | null; assignedAt: string }[] };
export type FilledDetail = { filled: FilledRow; versions: Version[]; signOffNote: string | null; copiedFrom: { id: string; reference: string | null } | null; savedTo: { id: string; name: string; folderId: string | null; folderName: string | null } | null };
export type LineAssignments = { lineId: string; lineName: string; isHidden: boolean; forms: { id: string; title: string; kind: string; isRetired: boolean; assignedByName: string | null; assignedAt: string }[] };

export const FORM_KINDS: [string, string][] = [["general", "General"], ["validation", "Validation"], ["fai", "FAI"], ["development", "Development"], ["salt-spray", "Salt Spray Test Reports"], ["supplier", "Supplier Comparisons"]];
export const kindLabel = (k: string) => FORM_KINDS.find(([v]) => v === k)?.[1] ?? k;
export const assignable = (k: string) => k === "validation" || k === "fai" || k === "development";
/** Validation and Development forms lock for everyone when they are completed. */
export const locksOnComplete = (k: string) => k === "validation" || k === "development";
export const filledTone = (s: string) => (s === "Signed off" ? "ok" : s === "Submitted" ? "warn" : "draft");

/** Product-line assignment folders. FAI forms sit with Validation, the way they always have. */
export const ASSIGNMENT_FOLDERS = [
  { id: "validation", label: "Validation", kinds: ["validation", "fai"] as const },
  { id: "development", label: "Development", kinds: ["development"] as const },
] as const;
export type AssignmentFolderId = (typeof ASSIGNMENT_FOLDERS)[number]["id"];
export const assignmentFolder = (id: string | undefined) => ASSIGNMENT_FOLDERS.find((f) => f.id === id) ?? null;
export const assignableIn = (folderId: string, kind: string) => ((assignmentFolder(folderId)?.kinds as readonly string[] | undefined) ?? []).includes(kind);
export const formsInFolder = <T extends { kind: string }>(forms: T[], folderId: string) => forms.filter((f) => assignableIn(folderId, f.kind));
export function lineAssignmentsInFolder(lines: LineAssignments[], folderId: string): LineAssignments[] {
  return lines.map((l) => ({ ...l, forms: formsInFolder(l.forms, folderId) }));
}
export const folderFormCount = (lines: LineAssignments[], folderId: string) =>
  lineAssignmentsInFolder(lines, folderId).reduce((n, l) => n + l.forms.length, 0);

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

/** The File Room folder the filled-form copies came from. References that start with this are source folder paths (joined with " / "). */
export const TEST_DATA_ROOT = "06_Test_Data_Projects";
/** The folder under Test Data Projects for each Filled Forms Kind, named exactly as in the File Room. */
export const FILLED_KIND_FOLDERS: Record<string, string> = {
  validation: "Validation Documents",
  development: "Development_Documents",
  "salt-spray": "Salt_Spray_Test Reports",
  supplier: "Supplier_Comparisions",
};

/** Folder names under the current Kind, from a form's source path. Null means no source folder under that Kind (a form filled in the app, or a file that sat at the Test Data Projects root). */
export function filledFolderParts(reference: string | null | undefined, kind: string): string[] | null {
  if (!reference) return null;
  const parts = reference.split(" / ");
  if (parts[0] !== TEST_DATA_ROOT) return null;
  if (!kind) return parts.slice(1);
  const section = FILLED_KIND_FOLDERS[kind];
  if (!section) return parts.slice(1);
  if (parts.length >= 2 && parts[1] === section) return parts.slice(2);
  return null;
}

/** Subfolders and forms at one place in the Kind's folder tree. Folder counts cover every form in or under that folder. */
export function filledAtFolder<T extends { reference: string | null }>(rows: T[], kind: string, folder: string[]): { folders: { name: string; count: number }[]; forms: T[] } {
  const counts = new Map<string, number>();
  const forms: T[] = [];
  for (const r of rows) {
    const parts = filledFolderParts(r.reference, kind);
    if (parts === null) {
      if (folder.length === 0) forms.push(r);
      continue;
    }
    if (parts.length < folder.length || folder.some((s, i) => parts[i] !== s)) continue;
    if (parts.length === folder.length) forms.push(r);
    else {
      const name = parts[folder.length];
      counts.set(name, (counts.get(name) ?? 0) + 1);
    }
  }
  const folders = [...counts].sort((a, b) => a[0].localeCompare(b[0])).map(([name, count]) => ({ name, count }));
  return { folders, forms };
}

/** The file name without its extension. A name with no extension is returned as-is. */
export function fileStem(name: string): string {
  const i = name.lastIndexOf(".");
  return i <= 0 ? name : name.slice(0, i);
}

const nameForbidden = new RegExp('[' + String.fromCharCode(92) + '/:*?"<>|]');

/**
 * Builds a file name from what the person typed, keeping the original extension. Blank uses the original name.
 * The typed text is used as-is (no numbering). Only Windows-illegal characters are refused.
 */
export function withTypedName(original: string, typed: string | null | undefined): { name: string; error?: string } {
  const raw = (typed ?? "").trim();
  if (!raw) return { name: original };
  const ext = original.includes(".") && original.lastIndexOf(".") > 0 ? original.slice(original.lastIndexOf(".") + 1) : "";
  let stem = raw;
  if (ext && stem.toLowerCase().endsWith("." + ext.toLowerCase())) stem = stem.slice(0, -(ext.length + 1));
  const name = ext ? `${stem}.${ext}` : stem;
  if (!name) return { name: original, error: "A name is required." };
  if (name.length > 255) return { name, error: "Names can be up to 255 characters." };
  if (name !== name.trim() || name.endsWith(".")) return { name, error: "Names can't start or end with a space or end with a dot." };
  if (name === "." || name === "..") return { name, error: "That name isn't allowed." };
  if (nameForbidden.test(name) || /[\x00-\x1f]/.test(name)) return { name, error: 'Names can\'t contain \\ / : * ? " < > |' };
  return { name };
}
