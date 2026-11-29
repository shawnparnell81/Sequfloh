import { describe, expect, it } from "vitest";
import { ScanDetector } from "./scanner";

function type(d: ScanDetector, text: string, start: number, gap: number) {
  let t = start;
  let out: string | null = null;
  for (const ch of text) out = d.feed(ch, (t += gap)) ?? out;
  return { out: d.feed("Enter", t + gap) ?? out, end: t + gap };
}

describe("keyboard-wedge scanner", () => {
  it("recognises a fast burst ending in Enter as a scan", () => {
    expect(type(new ScanDetector(), "TEST-0001", 1000, 10).out).toBe("TEST-0001");
  });
  it("ignores normal typing speed", () => {
    expect(type(new ScanDetector(), "TEST-0001", 1000, 150).out).toBeNull();
  });
  it("ignores codes that are too short", () => {
    expect(type(new ScanDetector(), "AB", 1000, 10).out).toBeNull();
  });
});
