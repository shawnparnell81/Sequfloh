import { fmtYmd } from "../lib/dates";
import { isOverdue, todayYmd } from "../lib/wo";

/** "Due 12/10/2026", or a red "Overdue · 12/08/2026" when the item is still open past its due date. */
export function DueTag({ item, today = todayYmd() }: { item: { status: string; dueDate: string | null }; today?: string }) {
  if (!item.dueDate) return null;
  const late = isOverdue(item, today);
  return <span className={`due${late ? " late" : ""}`}>{late ? "Overdue" : "Due"} · {fmtYmd(item.dueDate)}</span>;
}
