import { describe, expect, it } from "vitest";
import { fmtDateTime, fmtDay, fmtTime, fmtWeekdayDay, fmtYmd } from "./dates";

describe("shared date formatter", () => {
  it("is MM/DD/YYYY with zero-padded month and day", () => {
    expect(fmtDay(new Date(2026, 10, 28))).toBe("11/28/2026");
    expect(fmtDay(new Date(2026, 0, 5))).toBe("01/05/2026");
    expect(fmtDay("not a date")).toBe("");
  });
  it("adds a 12-hour time", () => {
    expect(fmtTime(new Date(2026, 6, 17, 0, 5))).toBe("12:05 AM");
    expect(fmtTime(new Date(2026, 6, 17, 13, 0))).toBe("1:00 PM");
    expect(fmtDateTime(new Date(2026, 6, 7, 8, 30))).toBe("07/07/2026 8:30 AM");
  });
  it("handles weekdays and day keys", () => {
    expect(fmtWeekdayDay(new Date(2026, 10, 28))).toBe("Saturday 11/28/2026");
    expect(fmtWeekdayDay(new Date(2026, 10, 24), true)).toBe("Tue 11/24/2026");
    expect(fmtYmd("2026-03-09")).toBe("03/09/2026");
  });
});
