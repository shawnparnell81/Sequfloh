import { beforeEach, describe, expect, it } from "vitest";
import { readSeen, seenStorageKey, unseenCount, writeSeen, type Notice } from "./notices";

const n = (key: string): Notice => ({ key, kind: "assigned", title: key, detail: null, link: "/", at: null });

describe("notices", () => {
  const store = new Map<string, string>();
  beforeEach(() => {
    store.clear();
    Object.defineProperty(globalThis, "localStorage", { configurable: true, value: { getItem: (k: string) => store.get(k) ?? null, setItem: (k: string, v: string) => store.set(k, v), removeItem: (k: string) => store.delete(k) } });
  });
  it("counts only the ones not seen yet", () => {
    expect(unseenCount([n("a"), n("b"), n("c")], new Set(["b"]))).toBe(2);
  });
  it("remembers seen keys per person and drops ones that left the bell", () => {
    writeSeen("u1", new Set(["a", "gone"]), [n("a"), n("b")]);
    expect([...readSeen("u1")]).toEqual(["a"]);
    expect(readSeen("u2").size).toBe(0);
  });
  it("ignores a damaged stored value", () => {
    store.set(seenStorageKey("u1"), "{not json");
    expect(readSeen("u1").size).toBe(0);
  });
});
