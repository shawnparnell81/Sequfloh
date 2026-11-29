import { describe, expect, it } from "vitest";
import { clock, code128, CODE128_PATTERNS, fullWindowFeatures, hours, totalSeconds } from "./wo";

describe("code128", () => {
  it("has a complete, well-formed pattern table", () => {
    expect(CODE128_PATTERNS).toHaveLength(107);
    CODE128_PATTERNS.forEach((p, i) => expect([...p].reduce((a, b) => a + Number(b), 0)).toBe(i === 106 ? 13 : 11));
  });
  it("encodes with start B, checksum and stop", () => {
    // 104 + 48·1 + 42·2 + 42·3 + 17·4 + 18·5 + 19·6 + 35·7 = 879; 879 mod 103 = 55.
    const w = code128("PJJ123C");
    expect(w.slice(0, 6).join("")).toBe("211214");
    expect(w.slice(-13, -7).join("")).toBe(CODE128_PATTERNS[55]);
    expect(w.slice(-7).join("")).toBe("2331112");
    expect(w.length).toBe(6 * 9 + 7); // start, 7 characters, checksum, stop
  });
  it("refuses characters set B can't carry", () => {
    expect(() => code128("A\u00e9")).toThrow();
  });
});

describe("time helpers", () => {
  it("formats clocks and totals", () => {
    expect(clock(3725)).toBe("01:02:05");
    expect(hours(35 * 60)).toBe("35m");
    expect(hours(2.44 * 3600)).toBe("2.4h");
  });
  it("adds running clocks to logged time", () => {
    const now = Date.parse("2026-01-01T10:00:00Z");
    expect(totalSeconds({ loggedSeconds: 60, running: [{ userId: "a", userName: "A", startedAt: "2026-01-01T09:59:00Z" }] }, now)).toBe(120);
  });
  it("asks for a full-screen window", () => {
    expect(fullWindowFeatures(1920, 1040)).toBe("popup=yes,left=0,top=0,width=1920,height=1040");
    expect(fullWindowFeatures(300, 200)).toContain("width=800");
  });
});
