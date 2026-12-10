export type BulkResult = { done: number; failed: { label: string; message: string }[] };

/** Runs one action per item, one at a time, so each order keeps its own rules and permission checks; failures are collected, not thrown. */
export async function runBulk<T>(items: T[], label: (item: T) => string, act: (item: T) => Promise<unknown>): Promise<BulkResult> {
  const result: BulkResult = { done: 0, failed: [] };
  for (const item of items) {
    try { await act(item); result.done++; } catch (e) { result.failed.push({ label: label(item), message: (e as Error).message }); }
  }
  return result;
}

export function bulkSummary(verb: string, total: number, r: BulkResult): string {
  const head = r.done === total ? `${verb} ${total} ${total === 1 ? "order" : "orders"}.` : `${verb} ${r.done} of ${total}.`;
  return r.failed.length ? `${head} ${r.failed.map((f) => `${f.label}: ${f.message}`).join(" · ")}` : head;
}
