import { fmtDay, fmtYmd } from "./dates";
import type { WoCard } from "./wo";

export type ProjectRow = {
  id: string; name: string; reference: string | null; customer: string | null; status: string; createdAt: string; createdByName: string | null;
  orders: number; openOrders: number; totalHours: number; peopleHours: number; crewHours: number; running: number; costTotal: number;
};
export type ProjectCost = { id?: string; description: string; amount: number; note: string | null };
export type ProjectDetail = {
  id: string; name: string; reference: string | null; customer: string | null; description: string | null; notes: string | null; status: string;
  closedAt: string | null; closedByName: string | null; cancelledAt: string | null; cancelledByName: string | null; cancelReason: string | null;
  createdAt: string; createdByName: string | null; updatedAt: string; updatedByName: string | null;
  totals: { totalHours: number; peopleHours: number; crewHours: number; personnel: number; dateFrom: string | null; dateTo: string | null; running: number; projectHours: number; costTotal: number };
  people: { userId: string; userName: string; entries: number; hours: number; first: string; last: string }[];
  orders: WoCard[]; orderHours: Record<string, number>;
  time: { id: string; userId: string; userName: string; activity: string | null; startedAt: string; endedAt: string | null; note: string | null; source: string }[];
  costs: ProjectCost[];
  reports: { id: string; seq: number; title: string; status: string; total: number | null; totalHours: number; createdAt: string }[];
};
export type CrewSession = { id: string; startedAt: string; endedAt: string; pausedMinutes: number; crewSize: number; lead: string | null; note: string | null; createdById: string | null; createdByName: string | null; laborHours: number };

export type CbScope = "wo" | "wos" | "project" | "period";
export type CbLink = { workOrderId: string; excluded: boolean };
export type CbPart = { partNumber: string; description: string | null; quantity: number; unitCost: number | null; lineCost?: number | null };
export type CbCost = { description: string; amount: number };
export type CbFound = { dateDiscovered: string | null; discoveredBy: string | null; purchaseOrder: string | null; qtyAffected: number | null; warrantyClaim: string | null; recallNumber: string | null; repairMethod: string | null };
export type CbKeyValue = { column: string; min: number; average: number; max: number; count: number };
export type CbTestFile = { fileId: string; on: string; name: string; batch: string | null; testDate: string | null; tested: number | null; passed: number | null; failed: number | null; keyValues: CbKeyValue[] };
export type CbFileRef = { fileId: string; on: string; name: string; at: string; by: string | null };
export type CbTimeEvent = { at: string; who: string; on: string; event: string };
export type CbOrder = { id: string; number: string; title: string; status: string; typeName: string; lineName: string | null; partNumber: string | null; quantity: number | null; excluded: boolean; hours: number; peopleHours: number; crewHours: number; people: number; closedByName: string | null; findings?: string | null; found?: CbFound | null };
export type Chargeback = {
  id: string; seq: number; title: string; scope: CbScope; projectId: string | null; projectName: string | null; includeProjectTime: boolean;
  periodStart: string | null; periodEnd: string | null; periodLabel: string | null; filterTypeId: string | null; filterLineId: string | null; typeName: string | null; lineName: string | null;
  supplier: string | null; supplierReference: string | null; workOrderNumber: string | null; partNumber: string | null; partDescription: string | null; taskDescription: string | null;
  result: string | null; quantityInspected: number | null; quantityBad: number | null; hourlyRate: number | null; discoveryMethod: string | null; supplierPartNumber: string | null;
  lotCodes: string | null; rootCause: string | null; correctiveAction: string | null; notes: string | null; sections: string[];
  crewHours: number; peopleHours: number; totalHours: number; personnel: number; dateFrom: string | null; dateTo: string | null;
  laborCost: number | null; partsCost: number; otherCost: number; total: number | null; totalledAt: string | null;
  status: string; cancelledAt: string | null; cancelledByName: string | null; cancelReason: string | null; createdAt: string; createdByName: string | null; updatedAt: string; updatedByName: string | null;
  stale: boolean; running: number; orders: CbOrder[]; parts: CbPart[]; costs: CbCost[];
  workers: { userName: string; entries: number; hours: number; first: string; last: string }[];
  byTech: { userName: string; on: string; hours: number }[];
  sessions: { on: string; startedAt: string; endedAt: string; pausedMinutes: number; crewSize: number; lead: string | null; note: string | null; laborHours: number }[];
  timeEvents: CbTimeEvent[];
  tests: { files: CbTestFile[]; tested: number; passed: number; failed: number };
  attachments: CbFileRef[]; photos: CbFileRef[]; eightD: CbFileRef[];
  timeLog: { userName: string; on: string; startedAt: string; endedAt: string; source: string; hours: number }[];
  summaries: { byType: { name: string; orders: number; hours: number }[]; byLine: { name: string; orders: number; hours: number }[]; byStatus: { name: string; orders: number }[] };
};
export type CbRow = {
  id: string; seq: number; title: string; scope: CbScope; supplier: string | null; workOrderNumber: string | null; partNumber: string | null; totalHours: number; total: number | null;
  status: string; createdAt: string; createdByName: string | null; projectName: string | null; periodLabel: string | null; orders: number; firstOrder: string | null;
};

/** Sections that can be ticked for the screen, print/PDF and Excel, in report order. On/off defaults come from Sequfloh. */
export const SECTIONS: { key: string; label: string; on: boolean; group: "report" | "summaries" }[] = [
  { key: "details", label: "Chargeback details", on: true, group: "report" },
  { key: "job", label: "Job", on: true, group: "report" },
  { key: "part", label: "Part details", on: true, group: "report" },
  { key: "task", label: "Task description", on: true, group: "report" },
  { key: "result", label: "Result and quantities", on: true, group: "report" },
  { key: "hours", label: "Total personnel and man hours", on: true, group: "report" },
  { key: "linked", label: "Linked work orders", on: true, group: "report" },
  { key: "parts", label: "Parts replaced", on: true, group: "report" },
  { key: "findings", label: "Findings", on: true, group: "report" },
  { key: "rootcause", label: "Supplier root cause", on: true, group: "report" },
  { key: "corrective", label: "Corrective action requested", on: true, group: "report" },
  { key: "workers", label: "Worker time summary", on: true, group: "report" },
  { key: "crew", label: "Crew time sessions", on: true, group: "report" },
  { key: "bytech", label: "Man hours by technician", on: true, group: "report" },
  { key: "notes", label: "Notes", on: true, group: "report" },
  { key: "summary", label: "Chargeback summary (rate and costs)", on: true, group: "report" },
  { key: "signoff", label: "Sign-off and signatures", on: true, group: "report" },
  { key: "timelog", label: "Detailed time log (clock on, pause, resume, clock off)", on: false, group: "report" },
  { key: "tests", label: "Test results", on: false, group: "report" },
  { key: "attachments", label: "Attachments", on: false, group: "report" },
  { key: "photos", label: "Photos and evidence", on: false, group: "report" },
  { key: "p_hours", label: "Total hours", on: false, group: "summaries" },
  { key: "p_type", label: "Hours by work order type", on: false, group: "summaries" },
  { key: "p_line", label: "Hours by product line", on: false, group: "summaries" },
  { key: "p_person", label: "Hours by person", on: false, group: "summaries" },
  { key: "p_counts", label: "Work order counts", on: false, group: "summaries" },
  { key: "p_detail", label: "Detail of every work order", on: false, group: "summaries" },
];
export const DEFAULT_SECTIONS = SECTIONS.filter((s) => s.on).map((s) => s.key);

export const SCOPES: { key: CbScope; label: string; hint: string }[] = [
  { key: "wo", label: "One work order", hint: "Link an order in the app, or type the number of one that isn't." },
  { key: "wos", label: "Several work orders", hint: "Link the orders. Each can be left out without unlinking it." },
  { key: "project", label: "A project", hint: "Every order in the project comes in. New orders join when the report is saved or regenerated." },
  { key: "period", label: "A period", hint: "Every order with time in the period, filtered by type, product line or project." },
];

export function scopeLabel(r: Pick<CbRow, "scope" | "projectName" | "periodLabel" | "orders" | "firstOrder" | "workOrderNumber">): string {
  switch (r.scope) {
    case "project": return `Project · ${r.projectName ?? "—"}`;
    case "period": return `Period · ${r.periodLabel ?? "—"}`;
    case "wos": return `${r.orders} work orders`;
    default: return r.firstOrder ?? r.workOrderNumber ?? "One work order";
  }
}

/** Money as typed in: blank stays blank (never shown as $0). */
/** Open projects for the Shop Floor, with any that have people clocked on listed first. */
export function floorProjects(rows: ProjectRow[]): ProjectRow[] {
  return rows
    .filter((p) => p.status === "Open")
    .slice()
    .sort((a, b) => (b.running - a.running) || a.name.localeCompare(b.name, "en"));
}

export function money(n: number | null | undefined): string {
  if (n === null || n === undefined) return "—";
  return n.toLocaleString("en-US", { style: "currency", currency: "USD" });
}
export function hrs(n: number | null | undefined): string {
  return n === null || n === undefined ? "—" : n.toFixed(2);
}

/** A local day, week (Monday start) or month containing `d`, as the instants the server needs plus a label. */
export function periodRange(kind: "day" | "week" | "month", d: Date): { start: Date; end: Date; label: string } {
  const start = new Date(d); start.setHours(0, 0, 0, 0);
  const end = new Date(start);
  const fmt = fmtDay;
  if (kind === "day") { end.setDate(end.getDate() + 1); return { start, end, label: fmt(start) }; }
  if (kind === "week") {
    start.setDate(start.getDate() - ((start.getDay() + 6) % 7));
    end.setTime(start.getTime()); end.setDate(end.getDate() + 7);
    const last = new Date(end); last.setDate(last.getDate() - 1);
    return { start, end, label: `Week of ${fmt(start)} – ${fmt(last)}` };
  }
  start.setDate(1);
  end.setTime(start.getTime()); end.setMonth(end.getMonth() + 1);
  return { start, end, label: start.toLocaleString("en-US", { month: "long", year: "numeric" }) };
}

/** A custom range: from the start of `from` to the end of `to` (both local dates, yyyy-mm-dd). */
export function customRange(from: string, to: string): { start: Date; end: Date; label: string } | null {
  if (!from || !to) return null;
  const [fy, fm, fd] = from.split("-").map(Number); const [ty, tm, td] = to.split("-").map(Number);
  const start = new Date(fy, fm - 1, fd); const end = new Date(ty, tm - 1, td + 1);
  if (end <= start) return null;
  return { start, end, label: `${fmtYmd(from)} – ${fmtYmd(to)}` };
}

/** Client-side preview of Sequfloh's money rules (the server re-totals on save). */
export function previewCosts(totalHours: number, rate: number | null, parts: CbPart[], costs: CbCost[]) {
  const round = (n: number) => Math.round((n + Number.EPSILON) * 100) / 100;
  const labor = rate === null ? null : round(totalHours * rate);
  const partsCost = round(parts.reduce((a, p) => a + (p.unitCost === null ? 0 : p.quantity * p.unitCost), 0));
  const other = round(costs.reduce((a, c) => a + c.amount, 0));
  const total = labor === null && costs.length === 0 ? null : round((labor ?? 0) + partsCost + other);
  return { labor, partsCost, other, total };
}
