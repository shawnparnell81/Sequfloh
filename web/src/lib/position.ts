// Keeps the floating Ask button fully on screen and remembers where each person drops it.
export type Pos = { x: number; y: number };
export const ASK_POS_KEY = "torqd.ask.position";

export function clampPos(p: Pos, size: { w: number; h: number }, view: { w: number; h: number }, margin = 8): Pos {
  const maxX = Math.max(margin, view.w - size.w - margin);
  const maxY = Math.max(margin, view.h - size.h - margin);
  return { x: Math.min(Math.max(p.x, margin), maxX), y: Math.min(Math.max(p.y, margin), maxY) };
}

export function parsePos(raw: string | null): Pos | null {
  if (!raw) return null;
  try {
    const v = JSON.parse(raw) as Pos;
    return Number.isFinite(v.x) && Number.isFinite(v.y) ? { x: v.x, y: v.y } : null;
  } catch {
    return null;
  }
}

/** A press only counts as a drag after the pointer moves a few pixels, so a tap still opens Ask. */
export function isDrag(start: Pos, now: Pos, threshold = 5): boolean {
  return Math.hypot(now.x - start.x, now.y - start.y) > threshold;
}
