import { describe, expect, it } from "vitest";
import { stampCss, stampFor, workbookView } from "./printStamp";

describe("stampFor", () => {
  const at = new Date(2026, 11, 9, 14, 5);
  it("marks ordinary printouts uncontrolled with the print date and person", () => {
    const s = stampFor(false, at, "Ann Lee");
    expect(s.label).toBe("UNCONTROLLED WHEN PRINTED");
    expect(s.printed).toMatch(/^Printed .*2026.* by Ann Lee$/);
  });
  it("marks travelers as a controlled copy and leaves out a missing name", () => {
    const s = stampFor(true, at, null);
    expect(s.label).toBe("CONTROLLED COPY");
    expect(s.printed).not.toMatch(/ by /);
  });
});

describe("workbookView", () => {
  it("leaves forms and workbook files unstamped so their page setup is exact", () => {
    expect(["/view/form/1", "/view/filled/2", "/view/wo-file/3", "/view/wo/4/form"].every(workbookView)).toBe(true);
    expect(["/view/wo/4/traveler", "/view/wo/4/drawing", "/view/wo/4/wi", "/view/report/5", "/view/chargeback/6"].some(workbookView)).toBe(false);
  });
});

describe("stampCss", () => {
  it("prints in the page margin and escapes quotes in names", () => {
    const css = stampCss({ label: "UNCONTROLLED WHEN PRINTED", hint: "Check", printed: 'Printed today by Bo "B" O\\Neil' });
    expect(css).toContain("@page { margin-bottom: 14mm;");
    expect(css).toContain('@bottom-left { content: "UNCONTROLLED WHEN PRINTED";');
    expect(css).toContain('content: "Check · Printed today by Bo \\"B\\" O\\\\Neil";');
  });
});
