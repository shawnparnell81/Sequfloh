import { describe, expect, it } from "vitest";
import { colorVars, logoUrl, NO_COMPANY } from "./company";

describe("company settings", () => {
  it("sets no colors when none is picked, so the app looks as it does now", () => {
    expect(colorVars(null)).toEqual({});
  });
  it("sets the brand color and its shades from the picked color", () => {
    const v = colorVars("#aa0000");
    expect(v["--brand"]).toBe("#aa0000");
    expect(v["--brand-tint"]).toContain("#aa0000");
  });
  it("has no logo address until a logo is uploaded", () => {
    expect(logoUrl(NO_COMPANY)).toBeNull();
    expect(logoUrl({ ...NO_COMPANY, logo: "123" })).toBe("/api/company/logo?v=123");
  });
});
