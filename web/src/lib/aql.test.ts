import { describe, expect, it } from "vitest";
import { aqlPlan, codeLetter } from "./aql";

const plan = (lot: number, aql: string, level: "I" | "II" | "III" = "II") => {
  const p = aqlPlan(lot, aql, level);
  return p && [p.letter, p.sampleSize, p.accept, p.reject];
};

describe("AQL lookup", () => {
  it("picks the Table I code letter", () => {
    expect("ABCDEFGHJKLMNPQR"[codeLetter(1000, "II")]).toBe("J");
    expect("ABCDEFGHJKLMNPQR"[codeLetter(1000, "I")]).toBe("G");
    expect("ABCDEFGHJKLMNPQR"[codeLetter(1000, "III")]).toBe("K");
    expect("ABCDEFGHJKLMNPQR"[codeLetter(600000, "II")]).toBe("Q");
  });

  it("reads Table II-A for common plans", () => {
    expect(plan(1000, "2.5")).toEqual(["J", 80, 5, 6]);
    expect(plan(1000, "1.0")).toEqual(["J", 80, 2, 3]);
    expect(plan(500, "1.0")).toEqual(["H", 50, 1, 2]);
    expect(plan(5000, "0.65")).toEqual(["L", 200, 3, 4]);
    expect(plan(1000, "6.5")).toEqual(["J", 80, 10, 11]);
  });

  it("follows the arrows to the plan they point at", () => {
    expect(plan(500, "0.65")).toEqual(["J", 80, 1, 2]);
    expect(plan(500, "0.40")).toEqual(["G", 32, 0, 1]);
    expect(plan(100, "0.10")).toEqual(["K", 125, 0, 1]);
    expect(plan(200000, "6.5")).toEqual(["L", 200, 21, 22]);
  });

  it("says to inspect every piece when the sample is the whole lot", () => {
    expect(aqlPlan(100, "0.10")?.inspectAll).toBe(true);
    expect(aqlPlan(5000, "1.0")?.inspectAll).toBe(false);
  });

  it("returns null for unusable input", () => {
    expect(aqlPlan(1, "1.0")).toBeNull();
    expect(aqlPlan(10.5, "1.0")).toBeNull();
    expect(aqlPlan(100, "3.0")).toBeNull();
  });
});
