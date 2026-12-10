import { describe, expect, it } from "vitest";
import { addRecent, togglePin, type Saved } from "./recent";

const r = (n: number): Saved => ({ kind: "wo", title: `WO-${n}`, detail: "", path: `/work-orders/${n}` });

describe("recent and pinned records", () => {
  it("keeps the newest eight, without repeats", () => {
    let list: Saved[] = [];
    for (let i = 1; i <= 10; i++) list = addRecent(list, r(i));
    list = addRecent(list, r(5));
    expect(list.map((s) => s.title)).toEqual(["WO-5", "WO-10", "WO-9", "WO-8", "WO-7", "WO-6", "WO-4", "WO-3"]);
  });
  it("pins and unpins by path", () => {
    let pins = togglePin([], r(1));
    pins = togglePin(pins, r(2));
    expect(pins.map((s) => s.title)).toEqual(["WO-1", "WO-2"]);
    expect(togglePin(pins, { ...r(1), title: "renamed" }).map((s) => s.title)).toEqual(["WO-2"]);
  });
  it("drops extra fields like exact or run", () => {
    expect(addRecent([], { ...r(1), exact: true } as Saved)[0]).toEqual(r(1));
  });
});
