import type { SearchHit } from "./api";

export type Saved = { kind: string; title: string; detail: string; path: string };
const RECENT_MAX = 8, PIN_MAX = 12;
const key = (which: "recent" | "pins", userId: string) => `torqd:${which}:${userId}`;

export function readSaved(which: "recent" | "pins", userId: string): Saved[] {
  try {
    const v = JSON.parse(localStorage.getItem(key(which, userId)) ?? "[]");
    return Array.isArray(v) ? v.filter((s) => s && typeof s.path === "string" && typeof s.title === "string") : [];
  } catch { return []; }
}

function write(which: "recent" | "pins", userId: string, list: Saved[]) {
  try { localStorage.setItem(key(which, userId), JSON.stringify(list)); } catch { /* still works for this visit */ }
}

const strip = (h: SearchHit | Saved): Saved => ({ kind: h.kind, title: h.title, detail: h.detail, path: h.path });

/** Puts a just-opened record at the top of the recent list (once), keeping the newest few. */
export function addRecent(list: Saved[], h: SearchHit | Saved): Saved[] {
  return [strip(h), ...list.filter((s) => s.path !== h.path)].slice(0, RECENT_MAX);
}

/** Pins a record, or unpins it if it is already pinned. */
export function togglePin(list: Saved[], h: SearchHit | Saved): Saved[] {
  return list.some((s) => s.path === h.path) ? list.filter((s) => s.path !== h.path) : [...list, strip(h)].slice(-PIN_MAX);
}

export function remember(userId: string, h: SearchHit | Saved) { write("recent", userId, addRecent(readSaved("recent", userId), h)); }
export function savePins(userId: string, list: Saved[]) { write("pins", userId, list); }
