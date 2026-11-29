export type ReportKind = "monthly" | "time" | "wo";
export const KINDS: { key: ReportKind; label: string; path: string; blurb: string }[] = [
  { key: "monthly", label: "Monthly", path: "/reports/monthly", blurb: "One month for the whole shop: orders opened and closed, hours, projects, chargebacks and forms." },
  { key: "time", label: "Time", path: "/reports/time", blurb: "Hours for a day, week, month or range: by person, day and order, with crew sessions." },
  { key: "wo", label: "Work orders", path: "/reports/work-orders", blurb: "Orders opened, closed, cancelled or worked in a period, by status, type and product line." },
];
export const kindLabel = (k: ReportKind) => (k === "monthly" ? "Monthly report" : k === "time" ? "Time report" : "Work order report");
export const REPORT_TABS = [{ path: "/reports", label: "Chargebacks" }, ...KINDS.map((k) => ({ path: k.path, label: k.label }))];

export type Kv = { label: string; value: number | string | null; format: "hours" | "count" | "money" | "date" | "days" | "text" };
export type CountRow = { label: string; count: number };
export type GroupRow = { label: string; orders: number; opened: number; closed: number; cancelled: number; people: number; crew: number; total: number };
export type HoursRow = { label: string; sub: string | null; entries: number; people: number; crew: number; total: number };
export type PersonRow = { person: string; entries: number; hours: number; first: string; last: string };
export type OrderRow = { id: string; number: string; title: string; type: string; line: string | null; project: string | null; status: string; part: string | null; createdAt: string; closedAt: string | null; closedBy: string | null;
  cancelledAt: string | null; openedIn: boolean; closedIn: boolean; cancelledIn: boolean; people: number; crew: number; total: number };
export type EntryRow = { person: string; on: string; start: string; end: string; hours: number; source: string };
export type CrewOut = { on: string; start: string; end: string; paused: number; crewSize: number; lead: string | null; hours: number };
export type ProjectOut = { id: string; name: string; status: string; orders: number; people: number; crew: number; total: number; openedIn: boolean; closedIn: boolean };
export type CbOut = { id: string; seq: number; title: string; supplier: string | null; totalHours: number; total: number | null };
export type FormOut = { id: string; form: string; reference: string | null; status: string; submittedAt: string | null; signedOffAt: string | null };
export type ReportData = {
  asOf: string; summary: Kv[]; byStatus: CountRow[]; byType: GroupRow[]; byLine: GroupRow[]; people: PersonRow[]; days: HoursRow[]; orderHours: HoursRow[]; orders: OrderRow[]; topOrders: OrderRow[];
  crew: CrewOut[]; entries: EntryRow[]; projects: ProjectOut[]; chargebacks: CbOut[]; forms: FormOut[]; running: number;
};
export type Report = {
  id: string; kind: ReportKind; kindLabel: string; seq: number; title: string; periodStart: string; periodEnd: string; periodLabel: string; timeZone: string;
  filterTypeId: string | null; filterLineId: string | null; filterProjectId: string | null; filterUserId: string | null; filterStatus: string | null; filterText: string;
  notes: string | null; sections: string[]; status: "Active" | "Cancelled"; cancelReason: string | null; cancelledAt: string | null; cancelledByName: string | null;
  createdAt: string; createdByName: string | null; updatedAt: string; updatedByName: string | null; data: ReportData;
};
export type ReportRow = { id: string; kind: ReportKind; seq: number; title: string; periodLabel: string; periodStart: string; periodEnd: string; status: string; createdAt: string; createdByName: string | null };
export type SectionDef = { key: string; label: string; on: boolean };
export type ReportFilters = {
  types: { id: string; name: string }[]; lines: { id: string; name: string }[]; projects: { id: string; name: string; status: string }[]; people: { id: string; name: string }[];
  statuses: string[]; sections: Record<ReportKind, SectionDef[]>;
};

export const hours = (n: number) => n.toFixed(2);

/** Shows a summary figure the way the app shows that kind of value elsewhere. Blank stays blank. */
export function fmtKv(k: Kv, fmtDate: (iso: string) => string): string {
  if (k.value === null || k.value === undefined || k.value === "") return "—";
  switch (k.format) {
    case "hours": return `${Number(k.value).toFixed(2)} h`;
    case "money": return Number(k.value).toLocaleString("en-US", { style: "currency", currency: "USD" });
    case "days": return `${Number(k.value).toFixed(1)} days`;
    case "date": return fmtDate(String(k.value));
    default: return String(k.value);
  }
}

/** "2026-11-24" from the server's day rows, shown in the app's usual date style. */
export function dayText(ymd: string): string {
  const [y, m, d] = ymd.split("-").map(Number);
  return new Date(y, m - 1, d).toLocaleDateString([], { dateStyle: "medium" });
}

/** The whole calendar month that holds "2026-11" (from an <input type="month">). */
export function monthRange(ym: string): { start: Date; end: Date; label: string } | null {
  const m = /^(\d{4})-(\d{2})$/.exec(ym);
  if (!m) return null;
  const start = new Date(Number(m[1]), Number(m[2]) - 1, 1);
  const end = new Date(Number(m[1]), Number(m[2]), 1);
  return { start, end, label: start.toLocaleString("en-US", { month: "long", year: "numeric" }) };
}

export function sumGroups(rows: GroupRow[]): GroupRow {
  return rows.reduce((a, r) => ({ ...a, orders: a.orders + r.orders, opened: a.opened + r.opened, closed: a.closed + r.closed, cancelled: a.cancelled + r.cancelled,
    people: a.people + r.people, crew: a.crew + r.crew, total: a.total + r.total }), { label: "Total", orders: 0, opened: 0, closed: 0, cancelled: 0, people: 0, crew: 0, total: 0 });
}
