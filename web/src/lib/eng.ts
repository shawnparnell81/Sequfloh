export type Line = { id: string; name: string; description: string | null; numberCode: string | null; isHidden: boolean; sortOrder: number; parts: number; noDrawing: number };
export type DrawingChip = { id: string; drawingNumber: string; title: string | null; revision: string | null; status: string | null };
export type PartRow = {
  id: string; productLineId: string; partNumber: string; description: string | null; drawingNumber: string | null; customer: string | null; notes: string | null;
  upc?: string | null; drawings?: number;
  /** The brands the part is under, by name. */
  brands?: string[];
  updatedAt: string; updatedByName: string | null; drawing: DrawingChip | null;
};
export type PartList = { counts: { all: number; noDrawing: number; linked: number; recent: number }; rows: PartRow[] };
export type LinkedDrawing = DrawingChip & {
  revisionId: string | null; fileName: string | null; linkedAt: string; linkedByName: string | null; method: string;
  vendor?: string | null; source?: string | null; folderPath?: string | null;
};
export type PartDetail = Omit<PartRow, "drawing" | "drawings" | "brands"> & {
  lineName: string; createdAt: string; createdByName: string | null;
  drawing: LinkedDrawing | null;
  drawings?: LinkedDrawing[];
  assembly?: PartAssembly | null;
  /** The part's other numbers from the parts file (OR #, NAPA, LINYI PN ...), exactly as written. */
  numbers?: { key: string; label: string; value: string }[];
  /** The other numbers this part can carry (by its line), for editing. */
  numberFields?: { key: string; label: string; max: number }[];
  /** The customers the part is for, from the customer list. */
  customers?: { id: string; name: string }[];
  /** The brands the part is under, from the brand list. */
  brands?: { id: string; name: string }[];
};
/** Component and cross part numbers of a CSA assembly, exactly as written. */
export type AssemblyValues = Record<(typeof assemblyFields)[number][0], string | null>;
export type PartAssembly = { values: AssemblyValues; updatedAt: string; updatedByName: string | null; sensenDrawing: { id: string; drawingNumber: string } | null };
/** Cross-reference numbers on a CSA part card, in the order Shawn's sheet lists them. */
export const crossRefFields = [
  ["jinboPn", "Jinbo Part #"], ["sensenNumber", "Sensen #"], ["oreillyPn", "OR #"], ["nissanPn", "Nissan VA #"],
  ["napaUsPn", "NAPA US #"], ["napaCaPn", "NAPA CA #"], ["napaPn", "NAPA PN"],
] as const;
/** Component part numbers on a CSA part card. */
export const componentFields = [
  ["springSeatPn", "Spring Seat PN"], ["springRestPn", "Spring Rest #"], ["topNutPn", "Top Nut PN / Size"],
  ["springPn", "Coil Spring PN"], ["topMountPn", "Top Mount PN"],
] as const;
export const assemblyFields = [...crossRefFields, ...componentFields] as const;
export type DrawingRow = {
  folderId?: string | null; folderName?: string | null; vendor?: string | null; source?: string | null;
  id: string; drawingNumber: string; title: string | null; productLineId: string | null; lineName: string | null; checkedOutByName: string | null;
  updatedAt: string; revision: string | null; status: string | null; fileName: string | null; parts: number;
};
export type RevisionRec = {
  id: string; seq: number; revision: string; status: string; fileName: string; contentType: string; size: number; note: string | null;
  createdAt: string; createdByName: string | null; statusChangedAt: string | null; statusChangedByName: string | null; markups: number;
};
export type DrawingDetail = {
  folderId?: string | null; folderName?: string | null; vendor?: string | null; source?: string | null; sourceFileId?: string | null;
  id: string; drawingNumber: string; title: string | null; productLineId: string | null; lineName: string | null;
  checkedOutById: string | null; checkedOutByName: string | null; checkedOutAt: string | null;
  createdAt: string; createdByName: string | null; updatedAt: string; updatedByName: string | null;
  revisions: RevisionRec[];
  parts: { id: string; partNumber: string; description: string | null; line: string; linkedAt: string; linkedByName: string | null; method: string }[];
};
export type MarkupRec = { id: string; page: number; kind: "pen" | "box" | "note"; geometry: number[]; color: string; text: string | null; createdAt: string; createdByName: string | null; createdById: string | null };
export type LinkPreview = {
  matches: { partId: string; partNumber: string; line: string; drawingNumber: string; drawingId: string; drawing: string; revision: string | null; source?: string | null; via?: string | null }[];
  unmatched: { partId: string; partNumber: string; line: string; drawingNumber: string }[];
  alreadyLinked: { partId: string; partNumber: string; line: string; drawingNumber: string | null; linkedDrawing: string; same: boolean }[];
  noDrawingNumber: number;
};
export type WiRow = { id: string; number: string; title: string; productLineId: string | null; lineName: string | null; status: string; updatedAt: string; approvedByName: string | null; approvedAt: string | null; revision: string | null; fileName: string | null; folderId?: string | null };
export type WiFolder = { id: string; name: string; parentId: string | null; workInstructions: number };
export type WiDetail = {
  instructionType?: string | null; documentType?: string | null;
  id: string; number: string; title: string; productLineId: string | null; lineName: string | null; status: string;
  approvedByName: string | null; approvedAt: string | null; approvalSignature?: string | null; approvalMeaning?: string | null; approvedRevision?: string | null; rejectedByName: string | null; rejectReason: string | null;
  createdAt: string; createdByName: string | null; updatedAt: string; updatedByName: string | null;
  revisions: { id: string; seq: number; revision: string; fileName: string; contentType: string; size: number; note: string | null; createdAt: string; createdByName: string | null }[];
};
export const REV_STATUSES = ["Draft", "Released", "Superseded"] as const;

/** Search lists drawings only after something is typed. Opening a folder still lists that folder's drawings. */
export function shouldListDrawings(q: string, folderId: string): boolean {
  return folderId !== "" || q.trim().length > 0;
}

/** A suggested drawing number from a file name: the name without its extension, exactly as written. The person confirms or changes it. */
export function numberFromFileName(name: string): string {
  const i = name.lastIndexOf(".");
  return (i > 0 ? name.slice(0, i) : name).trim();
}

export const statusTone = (s: string | null | undefined) =>
  s === "Released" ? "ok" : s === "Superseded" ? "off" : s === "In review" ? "review" : s === "Archived" ? "off" : "draft";

export type DrawingFolder = { id: string; name: string; parentId: string | null; drawings: number };
export type CustomerRec = { id: string; name: string; isHidden: boolean; sortOrder: number; parts: number; numberFields?: string[] };
/** A part-number field that can be a customer's own number, and the customer it belongs to by default. */
export type BrandRec = { id: string; name: string; isHidden: boolean; sortOrder: number; parts: number };
export type CustomerNumberField = { key: string; label: string; customer: string | null };
