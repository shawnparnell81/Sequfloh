import { describe, expect, it } from "vitest";
import { bulkSummary, runBulk } from "./bulk";

describe("runBulk", () => {
  it("runs every item in order and collects failures without stopping", async () => {
    const seen: number[] = [];
    const r = await runBulk([1, 2, 3], (n) => `WO-${n}`, async (n) => { seen.push(n); if (n === 2) throw new Error("needs sign-off"); });
    expect(seen).toEqual([1, 2, 3]);
    expect(r).toEqual({ done: 2, failed: [{ label: "WO-2", message: "needs sign-off" }] });
    expect(bulkSummary("Closed", 3, r)).toBe("Closed 2 of 3. WO-2: needs sign-off");
  });

  it("says how many were done when all succeed", async () => {
    expect(bulkSummary("Put on hold", 1, await runBulk(["a"], (s) => s, async () => undefined))).toBe("Put on hold 1 order.");
  });
});
