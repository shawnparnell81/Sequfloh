export const PERIODS = [30, 90, 365] as const;

export type Count = { name: string | null; count: number };
export type PartCount = { partNumber: string | null; count: number; quantity: number };
export interface Dashboard {
  days: number; since: string; today: string;
  ncr: { open: number; needsDecision: number; opened: number; quantity: number; byPart: PartCount[]; otherCount: number; dispositions: Count[] } | null;
  inspections: { open: number; overdue: number; requested: number; done: number; results: Count[]; critical: number; major: number; minor: number } | null;
  workOrders: { open: number; overdue: number; onHold: number; closed: number; faiReview: number; faiPass: number; faiFail: number } | null;
}

/** The local midnight that starts a period of `days` days ending today, as the instant the server compares against. */
export function periodStart(days: number, now: Date = new Date()): string {
  return new Date(now.getFullYear(), now.getMonth(), now.getDate() - days + 1).toISOString();
}

export type ParetoRow = { label: string; count: number; cumulative: number };

/** Pareto rows, largest first, with the running percentage of all NCRs. Parts past the top ones are grouped as "Other". */
export function pareto(top: PartCount[], other: number): ParetoRow[] {
  const rows = [...top].sort((a, b) => b.count - a.count).map((p) => ({ label: p.partNumber ?? "No part", count: p.count }));
  if (other > 0) rows.push({ label: "Other", count: other });
  const total = rows.reduce((s, r) => s + r.count, 0);
  let running = 0;
  return rows.map((r) => { running += r.count; return { ...r, cumulative: total ? Math.round((running / total) * 100) : 0 }; });
}
