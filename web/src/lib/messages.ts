export type ConvRow = { id: string; kind: "direct" | "group"; name: string; members: string[]; lastAt: string; lastFrom: string | null; preview: string; unread: number };
export type Member = { id: string; displayName: string; isActive: boolean; isOwner: boolean; joinedAt: string };
export type ConvFile = { id: string; fileId: string; name: string; version: number; size: number; senderName: string; createdAt: string; messageId: string };
export type ConvDetail = { id: string; kind: "direct" | "group"; name: string; createdByName: string | null; createdAt: string; members: Member[]; files: ConvFile[]; canManage: boolean; canModerate: boolean };
export type Attachment = { id: string; fileId: string; name: string; version: number; size: number };
export type Reaction = { emoji: string; count: number; mine: boolean; names: string[] };
export type Msg = {
  id: string; kind: "text" | "system"; senderId: string | null; senderName: string; body: string; createdAt: string; editedAt: string | null; deleted: boolean; mine: boolean; seen: boolean;
  attachments: Attachment[]; reactions: Reaction[];
};
export type Person = { id: string; displayName: string };

/** The emoji tray: plain Unicode, no add-on or paid service. */
export const EMOJI = [
  "👍", "👎", "👌", "🙏", "👏", "💪", "🙌", "👋", "✅", "❌", "⚠️", "❗", "❓", "🔥", "🎉", "💯",
  "😀", "😃", "😄", "😁", "😂", "🙂", "😉", "😊", "😎", "🤔", "😐", "😕", "😬", "😮", "😢", "😡",
  "❤️", "⭐", "👀", "⏰", "📎", "📌", "📝", "📦", "🔧", "🔩", "⚙️", "🛠️", "🚚", "🏭", "☕", "🍕",
];
export const QUICK_REACTIONS = ["👍", "✅", "❤️", "😂", "👀", "🎉"];

/** Puts text at the cursor and says where the cursor goes next. */
export function insertAt(value: string, start: number, end: number, text: string): { value: string; cursor: number } {
  const s = Math.max(0, Math.min(start, value.length)); const e = Math.max(s, Math.min(end, value.length));
  return { value: value.slice(0, s) + text + value.slice(e), cursor: s + text.length };
}

/** A message that is only one to three emoji shows large. */
export function onlyEmoji(s: string): boolean {
  const t = s.trim();
  if (!t || t.length > 24) return false;
  if (/[\p{L}\p{N}]/u.test(t.replace(/[\u{1F1E6}-\u{1F1FF}]/gu, ""))) return false;
  const parts = [...new Intl.Segmenter(undefined, { granularity: "grapheme" }).segment(t)].map((x) => x.segment).filter((x) => x.trim());
  return parts.length > 0 && parts.length <= 3 && parts.every((p) => /\p{Extended_Pictographic}/u.test(p));
}

/** "Today", "Yesterday" or the date, for the line between days in a conversation. */
export function dayLabel(iso: string, now = new Date()): string {
  const d = new Date(iso);
  const day = (x: Date) => new Date(x.getFullYear(), x.getMonth(), x.getDate()).getTime();
  const diff = Math.round((day(now) - day(d)) / 86400000);
  if (diff === 0) return "Today";
  if (diff === 1) return "Yesterday";
  return d.toLocaleDateString([], { weekday: "long", month: "short", day: "numeric", year: d.getFullYear() === now.getFullYear() ? undefined : "numeric" });
}

/** Messages from the same person within five minutes sit together without repeating the name. */
export function groupsWith(prev: Msg | undefined, m: Msg): boolean {
  if (!prev || prev.kind !== "text" || m.kind !== "text" || prev.senderId !== m.senderId) return false;
  if (dayLabel(prev.createdAt) !== dayLabel(m.createdAt)) return false;
  return new Date(m.createdAt).getTime() - new Date(prev.createdAt).getTime() < 5 * 60 * 1000;
}

export function timeShort(iso: string): string {
  return new Date(iso).toLocaleTimeString([], { hour: "numeric", minute: "2-digit" });
}

export function listTime(iso: string, now = new Date()): string {
  const d = new Date(iso);
  return dayLabel(iso, now) === "Today" ? timeShort(iso) : d.toLocaleDateString([], { month: "short", day: "numeric" });
}

export const isImage = (name: string) => /\.(png|jpe?g|gif|webp)$/i.test(name);
export const initials = (name: string) => name.split(/\s+/).map((w) => w[0]).filter(Boolean).slice(0, 2).join("").toUpperCase();
