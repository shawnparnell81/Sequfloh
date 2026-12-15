// Work orders, Shop Floor and Time: shared types and helpers.

export type Person = { userId: string; userName: string };
export type Running = Person & { startedAt: string };

export type WoType = { id: string; name: string; prefix: string; kind: "standard" | "repair" | "fai"; color: string; isActive: boolean; sortOrder: number; nextNumber: number; orders: number };

export type WoCard = {
  id: string; number: string; title: string; status: string; priority: string; dueDate: string | null; typeId: string; typeName: string; typeColor: string; kind: string;
  partNumber: string | null; customer: string | null; productLineId: string | null; lineName: string | null;
  siteId: string | null; siteName: string | null;
  signOffRequired: boolean; signedOff: boolean; holdReason: string | null; hasTime: boolean;
  createdAt: string; createdByName: string | null; closedAt: string | null; closedByName: string | null; cancelledAt: string | null;
  crew: Person[]; loggedSeconds: number; running: Running[];
  /** What an open FAI order is still missing, such as "No drawing linked". */
  faiGaps?: string[];
};

export type OnFloor = { userId: string; userName: string; workOrderId: string | null; workOrderNumber: string | null; activity: string | null; startedAt: string };
export type Board = { serverNow: string; counts: { inWork: number; unclaimed: number; onHold: number; closedToday: number }; orders: WoCard[]; onFloor: OnFloor[] };

/** A failed FAI order on the FAI Engineering Review list: waiting for a decision, or not accepted. */
export type FaiReviewItem = {
  card: WoCard; id: string; number: string; title: string; status: string; partNumber: string | null; customer: string | null;
  faiResult: string | null; faiDisposition: string | null; faiConcessionReason: string | null; faiResultNote: string | null; faiResultAt: string | null; faiResultByName: string | null;
  faiDecisionNote: string | null; faiDecidedAt: string | null; faiDecidedByName: string | null;
};

export type WoPartLine = { id?: string; partNumber: string; description: string | null; quantity: number; notes: string | null };
export type WoFile = { id: string; name: string; size: number; version: number; extension: string; updatedAt: string; updatedByName: string | null };
export type WoTime = { id: string; userId: string; userName: string; startedAt: string; endedAt: string | null; note: string | null; source: string };

export type WoDetail = {
  card: WoCard; typeName: string; kind: "standard" | "repair" | "fai"; typeColor: string;
  id: string; number: string; title: string; status: string; customer: string | null; quantity: number | null; notes: string | null; priority: string; dueDate: string | null; siteId: string | null; siteName: string | null; findings: string | null; workCompleted: string | null; include8D: boolean;
  dateDiscovered: string | null; discoveredBy: string | null; purchaseOrder: string | null; qtyAffected: number | null; warrantyClaim: string | null; recallNumber: string | null; repairMethod: string | null;
  partId: string | null; partNumber: string | null; partDescription: string | null; productLineId: string | null;
  drawing: WoDrawing | null;
  drawings?: WoDrawing[];
  partDrawings?: DrawingPick[];
  workInstruction: { id: string; number: string; title: string; status: string; revision: string | null; fileName: string | null } | null;
  validationForm: { id: string; title: string; name: string; version: number } | null;
  filledForm: { id: string; filledId: string; status: string; name: string; version: number; updatedAt: string; updatedByName: string | null } | null;
  signOffRequired: boolean; signedOffAt: string | null; signedOffByName: string | null; signOffNote: string | null;
  holdReason: string | null; startedAt: string | null; closedAt: string | null; closedByName: string | null; closeNote: string | null;
  cancelledAt: string | null; cancelledByName: string | null; cancelReason: string | null;
  faiResult: string | null; faiDisposition: string | null; faiConcessionReason: string | null; faiResultNote: string | null; faiResultAt: string | null; faiResultByName: string | null;
  ncr: { id: string; number: string } | null;
  faiDecisionNote: string | null; faiDecidedAt: string | null; faiDecidedByName: string | null;
  createdAt: string; createdByName: string | null; updatedAt: string; updatedByName: string | null;
  parts: WoPartLine[]; time: WoTime[]; files: WoFile[];
  project: { id: string; name: string; status: string } | null;
};

export type DrawingPick = {
  id: string; drawingNumber: string; title: string | null; revisionId: string | null; revision: string | null; revisionStatus: string | null;
  folderPath?: string | null; vendor?: string | null; source?: string | null; isOld?: boolean;
};

export type WoDrawing = {
  id: string; number: string; revision: string | null; revisionId: string | null; title: string | null; fileName: string | null; status: string | null;
  linkedAt?: string; linkedByName?: string | null; folderPath?: string | null; vendor?: string | null; source?: string | null;
};

/** Jinbo or Sensen when the drawing says so. Blank when it doesn't. */
export function drawingSource(d: { vendor?: string | null; source?: string | null } | null | undefined): string | null {
  const s = (d?.source ?? d?.vendor ?? "").trim();
  return s.length ? s : null;
}

/** True when the part's drawings include both a Jinbo drawing and a Sensen drawing. */
export function hasJinboAndSensen(rows: readonly { vendor?: string | null; source?: string | null }[]): boolean {
  let jinbo = false, sensen = false;
  for (const r of rows) {
    const s = drawingSource(r)?.toLowerCase();
    if (s === "jinbo") jinbo = true;
    if (s === "sensen") sensen = true;
  }
  return jinbo && sensen;
}

export type PartPick = {
  id: string; partNumber: string; description: string | null; customer: string | null; productLineId: string; lineName: string | null;
  /** Set by the server when the part was found by another of its numbers (OR #, NAPA ...). */
  matched?: { number: string; label: string } | null;
  /** When the part was found by another number: partNumber is that number (what goes on the order) and this is the Part Master number. */
  masterPartNumber?: string; matchedOn?: string;
  drawing: DrawingPick | null;
  drawings?: DrawingPick[];
};
export type WiPick = { id: string; number: string; title: string; status: string; revision: string | null };
export type FormPick = { id: string; title: string; kind: string; category: string | null; fileName: string | null };

export type TimeRow = {
  id: string; userId: string; userName: string; workOrderId: string | null; projectId: string | null; projectName: string | null; activity: string | null; startedAt: string; endedAt: string | null;
  note: string | null; source: string; updatedByName: string | null; workOrderNumber: string | null; workOrderTitle: string | null; pendingCorrection: boolean;
};
export type Correction = {
  id: string; timeEntryId: string; userId: string; userName: string; startedAt: string; endedAt: string; oldStartedAt: string | null; oldEndedAt: string | null;
  reason: string; status: string; decidedByName: string | null; decidedAt: string | null; decisionNote: string | null; createdAt: string; workOrderNumber: string | null;
};

export const TYPE_COLORS = ["orange", "yellow", "green", "blue", "red", "violet", "ink"] as const;
export const KIND_LABEL: Record<string, string> = { standard: "Standard", repair: "Repair (parts list and work instruction)", fai: "FAI (drawing and validation form)" };

/**
 * Active types offered on New Order. A module opens the form with its kind (`fai`, `repair`) and only that kind is offered.
 * With no kind (Work Orders, Shop Floor, Projects) every active type is offered.
 */
export function typesForNewOrder<T extends { isActive: boolean; kind: string }>(types: readonly T[], kind: string | null | undefined): T[] {
  const k = (kind ?? "").trim().toLowerCase();
  return types.filter((t) => t.isActive && (k === "" || t.kind === k));
}

/** Types whose name is this module's work order type. Standard kinds share one kind, so the module name is the type name. */
export function typeIdsNamed<T extends { id: string; name: string }>(types: readonly T[], name: string): string[] {
  const n = name.trim().toLowerCase();
  if (!n) return [];
  return types.filter((t) => t.name.trim().toLowerCase() === n).map((t) => t.id);
}

/** Active types with this exact name. An inspection request converts only into the "Inspection request" work order type. */
export function activeTypesNamed<T extends { name: string; isActive: boolean }>(types: readonly T[], name: string): T[] {
  const n = name.trim().toLowerCase();
  if (!n) return [];
  return types.filter((t) => t.isActive && t.name.trim().toLowerCase() === n);
}

/** Seconds as h:mm:ss for a running clock. */
export function clock(seconds: number): string {
  const s = Math.max(0, Math.floor(seconds));
  const h = Math.floor(s / 3600), m = Math.floor((s % 3600) / 60), r = s % 60;
  return `${String(h).padStart(2, "0")}:${String(m).padStart(2, "0")}:${String(r).padStart(2, "0")}`;
}

/** Seconds as a short total: 2.4h, or 35m under an hour. */
export function hours(seconds: number): string {
  if (seconds < 3600) return `${Math.round(seconds / 60)}m`;
  return `${(seconds / 3600).toFixed(1)}h`;
}

/** Everything logged on an order plus the clocks still running, as of `now` (ms). */
export function totalSeconds(card: Pick<WoCard, "loggedSeconds" | "running">, now: number): number {
  return card.loggedSeconds + card.running.reduce((a, r) => a + Math.max(0, (now - Date.parse(r.startedAt)) / 1000), 0);
}

export function initials(name: string): string {
  return name.split(/\s+/).filter(Boolean).map((w) => w[0]).slice(0, 2).join("").toUpperCase();
}

/** Window features for a full-screen window: the whole available screen, at the top-left corner. */
export function fullWindowFeatures(w: number, h: number): string {
  return `popup=yes,left=0,top=0,width=${Math.max(800, Math.floor(w))},height=${Math.max(600, Math.floor(h))}`;
}

/**
 * Opens a drawing, form or work instruction in its own full-size window, not a frame inside the page.
 * Must run straight from the click so the browser allows it. Returns false if a popup blocker stopped it.
 */
export function openFull(path: string, name: string): boolean {
  const win = window.open(path, name, fullWindowFeatures(window.screen.availWidth, window.screen.availHeight));
  if (!win) return false;
  try { win.moveTo(0, 0); win.resizeTo(window.screen.availWidth, window.screen.availHeight); win.focus(); } catch { /* some browsers refuse; the size from the features still applies */ }
  return true;
}

// ---------- Code 128 (set B) for traveler barcodes ----------
const C128 = [
  "212222", "222122", "222221", "121223", "121322", "131222", "122213", "122312", "132212", "221213",
  "221312", "231212", "112232", "122132", "122231", "113222", "123122", "123221", "223211", "221132",
  "221231", "213212", "223112", "312131", "311222", "321122", "321221", "312212", "322112", "322211",
  "212123", "212321", "232121", "111323", "131123", "131321", "112313", "132113", "132311", "211313",
  "231113", "231311", "112133", "112331", "132131", "113123", "113321", "133121", "313121", "211331",
  "231131", "213113", "213311", "213131", "311123", "311321", "331121", "312113", "312311", "332111",
  "314111", "221411", "431111", "111224", "111422", "121124", "121421", "141122", "141221", "112214",
  "112412", "122114", "122411", "142112", "142211", "241211", "221114", "413111", "241112", "134111",
  "111242", "121142", "121241", "114212", "124112", "124211", "411212", "421112", "421211", "212141",
  "214121", "412121", "111143", "111341", "131141", "114113", "114311", "411113", "411311", "113141",
  "114131", "311141", "411131", "211412", "211214", "211232", "2331112",
];
export const CODE128_PATTERNS = C128;

/** Bar/space widths (in modules) for `text` in Code 128 set B, with start, checksum and stop. Throws on characters set B can't carry. */
export function code128(text: string): number[] {
  const values = [...text].map((ch) => {
    const c = ch.charCodeAt(0);
    if (c < 32 || c > 126) throw new Error(`"${ch}" can't go in a barcode.`);
    return c - 32;
  });
  const check = values.reduce((sum, v, i) => sum + v * (i + 1), 104) % 103;
  return [104, ...values, check, 106].flatMap((v) => [...C128[v]].map(Number));
}

/** Today's calendar day on this computer, as "2026-12-09" (the form date inputs and the server use). */
export function todayYmd(now: Date = new Date()): string {
  return `${now.getFullYear()}-${String(now.getMonth() + 1).padStart(2, "0")}-${String(now.getDate()).padStart(2, "0")}`;
}

const OPEN_STATUSES = ["New", "In work", "On hold", "Open", "In progress"];

/** Still open and its due date is before today. Closed, cancelled and undated work is never overdue. */
export function isOverdue(item: { status: string; dueDate: string | null }, today: string): boolean {
  return !!item.dueDate && OPEN_STATUSES.includes(item.status) && item.dueDate.slice(0, 10) < today;
}

export const HAS_TIME = "This order has time logged, so it can't be deleted. Cancel it instead; the time stays counted.";

/** A picker hit with the number it was found by as its part number, as QualGuard IQ's picker does; the Part Master number is kept in masterPartNumber. */
export function withMatch(p: PartPick): PartPick {
  return p.matched ? { ...p, partNumber: p.matched.number, masterPartNumber: p.partNumber, matchedOn: p.matched.label } : p;
}

export type TesterFile = { id: string; fileId: string; fileName: string; batch: string | null; testDate: string | null; tested: number | null; passed: number | null; failed: number | null; uploadedByName: string | null; createdAt: string };
export type TesterColumns = { resultColumn: string | null; passValues: string; valueColumns: string; batchColumn: string | null; dateColumn: string | null };
export type TesterFilesInfo = { files: TesterFile[]; columns: TesterColumns; defaultPassValues: string[] };
