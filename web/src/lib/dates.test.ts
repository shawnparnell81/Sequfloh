import { describe, expect, it } from "vitest";
import { fmtDay, fmtYmd, setCompanyDate, setPersonalDate } from "./dates";

describe("date format", () => {
  it("stays MM/DD/YYYY until a setting changes it, and a personal choice wins", () => {
    setCompanyDate("MM/DD/YYYY");
    setPersonalDate(null);
    expect(fmtDay(new Date(2026, 10, 28))).toBe("11/28/2026");
    expect(fmtYmd("2026-11-28")).toBe("11/28/2026");
    setCompanyDate("DD/MM/YYYY");
    expect(fmtYmd("2026-11-28")).toBe("28/11/2026");
    setPersonalDate("YYYY-MM-DD");
    expect(fmtYmd("2026-11-28")).toBe("2026-11-28");
    setPersonalDate(null);
    setCompanyDate("MM/DD/YYYY");
    expect(fmtYmd("2026-11-28")).toBe("11/28/2026");
  });
});
