import { describe, expect, it } from "vitest";
import { accentCss, colorVars, prefKey, effectiveMode, logoUrl, mainColor, NO_COMPANY, NO_LOOK, parseLook } from "./company";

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
  it("uses the person's own light or dark choice over the company default", () => {
    const dark = { ...NO_COMPANY, mode: "dark" as const };
    expect(effectiveMode(NO_COMPANY, "")).toBe("light");
    expect(effectiveMode(dark, "")).toBe("dark");
    expect(effectiveMode(NO_COMPANY, "dark")).toBe("dark");
    expect(effectiveMode(dark, "light")).toBe("light");
  });
});

describe("personal look", () => {
  it("reads saved choices and ignores anything malformed", () => {
    expect(parseLook(null)).toEqual(NO_LOOK);
    expect(parseLook("not json")).toEqual(NO_LOOK);
    expect(parseLook('{"accent":"#7c3aed","contrast":true,"soft":true,"text":"large","compact":true}')).toEqual({ accent: "#7c3aed", contrast: true, soft: true, text: "large", compact: true });
    expect(parseLook('{"accent":"red;--x:1","contrast":"yes"}')).toEqual(NO_LOOK);
  });
  it("uses the person's accent over the company color, and the company color when none is picked", () => {
    const co = { ...NO_COMPANY, color: "#aa0000" };
    expect(mainColor(co, NO_LOOK)).toBe("#aa0000");
    expect(mainColor(co, { ...NO_LOOK, accent: "#2563eb" })).toBe("#2563eb");
    expect(mainColor(NO_COMPANY, NO_LOOK)).toBeNull();
  });
});

describe("accentCss", () => {
  it("overrides the brand on screen only, and is empty with no accent", () => {
    const css = accentCss(colorVars("#7c3aed"));
    expect(css.startsWith("@media screen { :root {")).toBe(true);
    expect(css).toContain("--brand: #7c3aed !important;");
    expect(accentCss({})).toBe("");
  });
});

describe("prefKey", () => {
  it("keys personal choices by person, and stores nothing when signed out", () => {
    expect(prefKey("torqd.look", "u1")).toBe("torqd.look:u1");
    expect(prefKey("torqd.look", "u2")).not.toBe(prefKey("torqd.look", "u1"));
    expect(prefKey("torqd.theme", "")).toBe("");
  });
});
