import { describe, expect, it } from "vitest";
import { pareto, periodStart } from "./quality";

describe("pareto", () => {
  it("sorts largest first and adds the running percentage", () => {
    expect(pareto([{ partNumber: "B", count: 1, quantity: 0 }, { partNumber: "A", count: 3, quantity: 5 }], 0)).toEqual([
      { label: "A", count: 3, cumulative: 75 },
      { label: "B", count: 1, cumulative: 100 },
    ]);
  });

  it("names records without a part and puts Other last", () => {
    expect(pareto([{ partNumber: null, count: 2, quantity: 0 }], 2).map((r) => [r.label, r.cumulative])).toEqual([["No part", 50], ["Other", 100]]);
  });

  it("returns nothing when there are no NCRs", () => {
    expect(pareto([], 0)).toEqual([]);
  });
});

describe("periodStart", () => {
  it("starts at local midnight days - 1 days ago", () => {
    const start = new Date(periodStart(30, new Date(2026, 11, 9, 23, 30)));
    expect([start.getFullYear(), start.getMonth(), start.getDate(), start.getHours(), start.getMinutes()]).toEqual([2026, 10, 10, 0, 0]);
  });
});
