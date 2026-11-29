import { describe, expect, it } from "vitest";
import { dayText, fmtKv, monthRange, sumGroups } from "./reports";

describe("report helpers", () => {
  it("covers a whole month", () => {
    const r = monthRange("2026-11")!;
    expect(r.start).toEqual(new Date(2026, 10, 1));
    expect(r.end).toEqual(new Date(2026, 11, 1));
    expect(r.label).toBe("November 2026");
    expect(monthRange("2026-1")).toBeNull();
    expect(monthRange("2026-12")!.end).toEqual(new Date(2027, 0, 1));
  });
  it("formats summary figures and leaves blanks blank", () => {
    const d = (s: string) => `D:${s}`;
    expect(fmtKv({ label: "x", value: 17.5, format: "hours" }, d)).toBe("17.50 h");
    expect(fmtKv({ label: "x", value: 1137.7, format: "money" }, d)).toBe("$1,137.70");
    expect(fmtKv({ label: "x", value: null, format: "days" }, d)).toBe("—");
    expect(fmtKv({ label: "x", value: 2.25, format: "days" }, d)).toBe("2.3 days");
    expect(fmtKv({ label: "x", value: "2026-11-24T13:00:00Z", format: "date" }, d)).toBe("D:2026-11-24T13:00:00Z");
    expect(fmtKv({ label: "x", value: 0, format: "count" }, d)).toBe("0");
  });
  it("adds group rows and reads day keys as local days", () => {
    const g = { label: "a", orders: 2, opened: 1, closed: 1, cancelled: 0, people: 1.5, crew: 3, total: 4.5 };
    expect(sumGroups([g, { ...g, label: "b" }])).toMatchObject({ label: "Total", orders: 4, total: 9 });
    expect(dayText("2026-11-24")).toBe(new Date(2026, 10, 24).toLocaleDateString([], { dateStyle: "medium" }));
  });
});
