export type NoticeKind = "overdue" | "decision" | "signoff" | "approval" | "assigned" | "mention";
export type Notice = { key: string; kind: NoticeKind; title: string; detail: string | null; link: string; at: string | null };

export const NOTICE_LABEL: Record<NoticeKind, string> = {
  overdue: "Overdue", decision: "Needs a decision", signoff: "Sign-off", approval: "To approve", assigned: "Assigned to you", mention: "Mentioned you",
};

export const seenStorageKey = (userId: string) => `torqd.notices.seen.${userId}`;

export function readSeen(userId: string): Set<string> {
  try {
    const v = JSON.parse(localStorage.getItem(seenStorageKey(userId)) ?? "[]");
    return new Set(Array.isArray(v) ? v.filter((k): k is string => typeof k === "string") : []);
  } catch {
    return new Set();
  }
}

/** Keeps only keys still in the bell, so the stored list never grows past what's showing. */
export function writeSeen(userId: string, seen: Set<string>, current: Notice[]) {
  const keep = current.filter((n) => seen.has(n.key)).map((n) => n.key);
  try { localStorage.setItem(seenStorageKey(userId), JSON.stringify(keep)); } catch { /* the badge still updates for this visit */ }
}

export const unseenCount = (items: Notice[], seen: Set<string>) => items.filter((n) => !seen.has(n.key)).length;
