import { fmtDay, fmtTime, fmtWeekdayDay } from "./dates";

export type ConvKind = "direct" | "group" | "wo" | "channel";
export type ConvRow = { id: string; kind: ConvKind; name: string; members: string[]; peerId?: string | null; lastAt: string; lastFrom: string | null; preview: string; unread: number };
export type Member = { id: string; displayName: string; isActive: boolean; isOwner: boolean; joinedAt: string };
export type ConvFile = { id: string; fileId: string; name: string; version: number; size: number; senderName: string; createdAt: string; messageId: string };
export type ConvDetail = { id: string; kind: ConvKind; name: string; workOrderId?: string | null; productLineId?: string | null; createdByName: string | null; createdAt: string; members: Member[]; files: ConvFile[]; pinned: Pinned[]; canManage: boolean; canModerate: boolean };
export type Channel = { productLineId: string; name: string; description: string | null; conversationId: string | null; members: number; joined: boolean };
/** The avatar text for a conversation that isn't a person. */
export const convBadge = (kind: ConvKind) => (kind === "wo" ? "WO" : kind === "direct" ? "" : "#");
export type Pinned = { id: string; senderName: string; body: string; createdAt: string; pinnedAt: string; pinnedByName: string | null };
export type Attachment = { id: string; fileId: string; name: string; version: number; size: number };
export type Reaction = { emoji: string; count: number; mine: boolean; names: string[] };
export type Msg = {
  id: string; kind: "text" | "system"; senderId: string | null; senderName: string; body: string; createdAt: string; editedAt: string | null; deleted: boolean; mine: boolean; seen: boolean;
  attachments: Attachment[]; reactions: Reaction[]; pinnedAt: string | null; pinnedByName: string | null;
};
export type Person = { id: string; displayName: string };

/** The emoji tray: plain Unicode, no add-on or paid service. */
export const EMOJI = [
  "👍", "👎", "👌", "🙏", "👏", "💪", "🙌", "👋", "✅", "❌", "⚠️", "❗", "❓", "🔥", "🎉", "💯",
  "😀", "😃", "😄", "😁", "😂", "🙂", "😉", "😊", "😎", "🤔", "😐", "😕", "😬", "😮", "😢", "😡",
  "❤️", "⭐", "👀", "⏰", "📎", "📌", "📝", "📦", "🔧", "🔩", "⚙️", "🛠️", "🚚", "🏭", "☕", "🍕",
];
/** One tap sends these as a big message on their own. */
export const STICKERS = [
  "👍💯", "🔥🔥🔥", "✅🎉", "🙌", "☕⏰", "🔧💪", "🏭💯", "🚚💨", "🎯", "🥳", "🤝", "🍕🎉", "💡", "😅", "👀", "🏆",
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
  return fmtWeekdayDay(d);
}

/** Messages from the same person within five minutes sit together without repeating the name. */
export function groupsWith(prev: Msg | undefined, m: Msg): boolean {
  if (!prev || prev.kind !== "text" || m.kind !== "text" || prev.senderId !== m.senderId) return false;
  if (dayLabel(prev.createdAt) !== dayLabel(m.createdAt)) return false;
  return new Date(m.createdAt).getTime() - new Date(prev.createdAt).getTime() < 5 * 60 * 1000;
}

export function timeShort(iso: string): string {
  return fmtTime(iso);
}

export function listTime(iso: string, now = new Date()): string {
  const d = new Date(iso);
  return dayLabel(iso, now) === "Today" ? timeShort(iso) : fmtDay(d);
}

export const isImage = (name: string) => /\.(png|jpe?g|gif|webp)$/i.test(name);
export const initials = (name: string) => name.split(/\s+/).map((w) => w[0]).filter(Boolean).slice(0, 2).join("").toUpperCase();

/** The "@name" being typed right before the cursor, if any. */
export function mentionAt(text: string, cursor: number): { start: number; query: string } | null {
  const m = /(^|\s)@([^\s@][^@\n]{0,29})?$/.exec(text.slice(0, cursor));
  return m ? { start: m.index + m[1].length, query: m[2] ?? "" } : null;
}

/** Splits a message so each "@Full Name" of a known person can be highlighted. */
export function mentionParts(body: string, names: string[]): { text: string; name?: string }[] {
  const known = [...new Set(names.filter((n) => n.trim()))].sort((a, b) => b.length - a.length);
  if (known.length === 0 || !body.includes("@")) return [{ text: body }];
  const esc = (s: string) => s.replace(/[.*+?^${}()|[\]\\]/g, "\\$&");
  const re = new RegExp(`@(${known.map(esc).join("|")})`, "g");
  const out: { text: string; name?: string }[] = [];
  let at = 0;
  for (const m of body.matchAll(re)) {
    if (m.index > at) out.push({ text: body.slice(at, m.index) });
    out.push({ text: m[0], name: m[1] });
    at = m.index + m[0].length;
  }
  if (at < body.length) out.push({ text: body.slice(at) });
  return out;
}

/** "Ann is typing…", "Ann and Bob are typing…", "3 people are typing…". */
export function typingLine(names: string[]): string {
  if (names.length === 0) return "";
  if (names.length === 1) return `${names[0]} is typing…`;
  if (names.length === 2) return `${names[0]} and ${names[1]} are typing…`;
  return `${names.length} people are typing…`;
}
