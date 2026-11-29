import { describe, expect, it } from "vitest";
import { dayLabel, groupsWith, insertAt, onlyEmoji, type Msg } from "./messages";

const msg = (p: Partial<Msg>): Msg => ({ id: "1", kind: "text", senderId: "a", senderName: "Test A", body: "", createdAt: "2026-11-28T15:00:00Z", editedAt: null, deleted: false, mine: false, seen: false, attachments: [], reactions: [], ...p });

describe("messages helpers", () => {
  it("puts an emoji at the cursor", () => {
    expect(insertAt("Test done", 4, 4, " 👍")).toEqual({ value: "Test 👍 done", cursor: 7 });
    expect(insertAt("Test xx", 5, 7, "🎉")).toEqual({ value: "Test 🎉", cursor: 7 });
  });
  it("spots messages that are only emoji", () => {
    expect(onlyEmoji("👍")).toBe(true);
    expect(onlyEmoji("🎉 🔥 ✅")).toBe(true);
    expect(onlyEmoji("👍👍👍👍")).toBe(false);
    expect(onlyEmoji("ok 👍")).toBe(false);
    expect(onlyEmoji("12")).toBe(false);
  });
  it("labels days", () => {
    const now = new Date(2026, 10, 28, 12);
    expect(dayLabel(new Date(2026, 10, 28, 8).toISOString(), now)).toBe("Today");
    expect(dayLabel(new Date(2026, 10, 27, 23).toISOString(), now)).toBe("Yesterday");
  });
  it("groups a person's messages sent close together", () => {
    const a = msg({});
    expect(groupsWith(a, msg({ createdAt: "2026-11-28T15:03:00Z" }))).toBe(true);
    expect(groupsWith(a, msg({ createdAt: "2026-11-28T15:09:00Z" }))).toBe(false);
    expect(groupsWith(a, msg({ senderId: "b", createdAt: "2026-11-28T15:01:00Z" }))).toBe(false);
    expect(groupsWith(msg({ kind: "system" }), msg({}))).toBe(false);
  });
});
