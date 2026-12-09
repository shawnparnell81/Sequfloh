import { describe, expect, it } from "vitest";

/** A type is an AQL inspection when it is AQL or starts with AQL and a space. */
export function isAqlType(type: string | null | undefined): boolean {
  const t = (type ?? "").trim();
  return /^aql$/i.test(t) || /^aql /i.test(t);
}

describe("AQL inspection type", () => {
  it("treats AQL sampling as AQL and leaves other types alone", () => {
    expect(isAqlType("AQL sampling")).toBe(true);
    expect(isAqlType("AQL")).toBe(true);
    expect(isAqlType("Incoming")).toBe(false);
    expect(isAqlType("")).toBe(false);
    expect(isAqlType(null)).toBe(false);
  });
});
