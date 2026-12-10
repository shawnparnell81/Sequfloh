import { describe, expect, it } from "vitest";
import { dayLabel, groupsWith, insertAt, mentionAt, mentionParts, onlyEmoji, STICKERS, typingLine, type Msg } from "./messages";

const msg = (p: Partial<Msg>): Msg => ({ id: "1", kind: "text", senderId: "a", senderName: "Test A", body: "", createdAt: "2026-11-28T15:00:00Z", editedAt: null, deleted: false, mine: false, seen: false, attachments: [], reactions: [], pinnedAt: null, pinnedByName: null, ...p });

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

  it("finds the @name being typed", () => {
    expect(mentionAt("hey @Te", 7)).toEqual({ start: 4, query: "Te" });
    expect(mentionAt("@", 1)).toEqual({ start: 0, query: "" });
    expect(mentionAt("hey @Test B", 11)).toEqual({ start: 4, query: "Test B" });
    expect(mentionAt("mail a@b", 8)).toBeNull();
    expect(mentionAt("hey @Te\nnext", 12)).toBeNull();
    expect(mentionAt("plain", 5)).toBeNull();
  });

  it("highlights only known names, longest first", () => {
    expect(mentionParts("hi @Test Bob and @Test Bobby, ask @Nobody", ["Test Bob", "Test Bobby"])).toEqual([
      { text: "hi " }, { text: "@Test Bob", name: "Test Bob" }, { text: " and " }, { text: "@Test Bobby", name: "Test Bobby" }, { text: ", ask @Nobody" },
    ]);
    expect(mentionParts("a (b) @C.D", ["C.D"])).toEqual([{ text: "a (b) " }, { text: "@C.D", name: "C.D" }]);
    expect(mentionParts("no mentions", ["Test Bob"])).toEqual([{ text: "no mentions" }]);
  });

  it("says who is typing", () => {
    expect(typingLine([])).toBe("");
    expect(typingLine(["Ann"])).toBe("Ann is typing…");
    expect(typingLine(["Ann", "Bob"])).toBe("Ann and Bob are typing…");
    expect(typingLine(["A", "B", "C"])).toBe("3 people are typing…");
  });

  it("stickers send as big emoji", () => {
    expect(STICKERS.every(onlyEmoji)).toBe(true);
  });
});
