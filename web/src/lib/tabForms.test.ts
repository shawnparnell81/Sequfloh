import { describe, expect, it } from "vitest";
import { matchBlank, sectionsOnPage } from "./tabForms";
import { uploadKey } from "./tabPages";

const blank = (title: string, kind = "general", fileName = `${title}.xlsx`, category: string | null = null) =>
  ({ title, fileName, category, kind });

describe("blank form tabs", () => {
  it("puts a SCAR blank on the supplier tab and an NCR blank on the NCR tab", () => {
    expect(matchBlank(blank("Blank SCAR"))).toEqual({ status: "match", tab: "suppliers", section: "SCAR" });
    expect(matchBlank(blank("Supplier corrective action request", "general", "SCAR-form.docx"))).toEqual({ status: "match", tab: "suppliers", section: "SCAR" });
    expect(matchBlank(blank("Blank NCR", "general", "NCR form.xlsx"))).toEqual({ status: "match", tab: "ncr", section: "NCR" });
    expect(matchBlank(blank("Nonconformance report"))).toEqual({ status: "match", tab: "ncr", section: "NCR" });
  });

  it("puts an 8D blank in the NCR tab's 8D section and keeps CAPA separate", () => {
    expect(matchBlank(blank("8D Report"))).toEqual({ status: "match", tab: "ncr", section: "8D" });
    expect(matchBlank(blank("G8D"))).toEqual({ status: "match", tab: "ncr", section: "8D" });
    expect(matchBlank(blank("Eight Discipline"))).toEqual({ status: "match", tab: "ncr", section: "8D" });
    expect(matchBlank(blank("CAPA form"))).toEqual({ status: "match", tab: "capa", section: "CAPA" });
    expect(matchBlank(blank("CAPA 8D"))).toEqual({ status: "unclear", tabs: ["ncr", "capa"] });
  });

  it("uses the form kind when that kind has one tab", () => {
    expect(matchBlank(blank("Anything", "fai"))).toEqual({ status: "match", tab: "fai", section: "FAI" });
    expect(matchBlank(blank("NCR mention", "validation"))).toEqual({ status: "match", tab: "validation", section: "Validation" });
    expect(matchBlank(blank("SCAR log", "supplier"))).toEqual({ status: "match", tab: "suppliers", section: "SCAR" });
    expect(matchBlank(blank("Comparison", "supplier", "Supplier Comparison.csv"))).toEqual({ status: "match", tab: "suppliers", section: "Supplier" });
    expect(matchBlank(blank("Spray", "salt-spray", "Salt Spray.csv"))).toEqual({ status: "none" });
  });

  it("matches other tabs only from a clear name", () => {
    expect(matchBlank(blank("Work instruction", "general", "WI-001.pdf"))).toEqual({ status: "match", tab: "wi", section: "Work instruction" });
    expect(matchBlank(blank("Internal audit"))).toEqual({ status: "match", tab: "audits", section: "Audit" });
    expect(matchBlank(blank("First article"))).toEqual({ status: "match", tab: "fai", section: "FAI" });
    expect(matchBlank(blank("Weekly notes"))).toEqual({ status: "none" });
    expect(matchBlank(blank("NCR 8D"))).toEqual({ status: "unclear", tabs: ["ncr"] });
    expect(matchBlank(blank("First article inspection"))).toEqual({ status: "unclear", tabs: ["fai", "inspection"] });
  });

  it("shows NCR and 8D as two sections on the NCR tab", () => {
    const forms = [blank("Blank NCR"), blank("8D Report"), blank("Blank SCAR"), blank("Weekly notes")];
    expect(sectionsOnPage(forms, "/m/ncr", "").map((s) => s.section)).toEqual(["NCR", "8D"]);
    expect(sectionsOnPage(forms, "/m/ncr/8d", "").map((s) => s.section)).toEqual(["NCR", "8D"]);
    expect(sectionsOnPage(forms, "/m/suppliers", "").map((s) => [s.section, s.forms[0].title])).toEqual([["SCAR", "Blank SCAR"]]);
    expect(sectionsOnPage(forms, "/m/capa", "")).toEqual([]);
  });
});

describe("tab uploads", () => {
  it("adds an upload key on a tab that has none, and skips tabs that already upload", () => {
    expect(uploadKey("/m/ncr", "")).toBe("ncr");
    expect(uploadKey("/m/ncr/8d", "")).toBe("ncr");
    expect(uploadKey("/m/suppliers", "")).toBe("suppliers");
    expect(uploadKey("/m/scars", "")).toBe("suppliers");
    expect(uploadKey("/files", "")).toBeNull();
    expect(uploadKey("/engineering/drawings", "")).toBeNull();
    expect(uploadKey("/engineering/wi", "")).toBeNull();
    expect(uploadKey("/engineering/procedures", "")).toBeNull();
    expect(uploadKey("/forms/filled", "?kind=validation")).toBeNull();
    expect(uploadKey("/forms/filled", "?kind=development")).toBeNull();
    expect(uploadKey("/forms/filled", "")).toBe("filled-forms");
    expect(uploadKey("/forms/assign/validation", "")).toBe("assignments");
    expect(uploadKey("/m/ncr/11111111-1111-1111-1111-111111111111", "")).toBeNull();
    expect(uploadKey("/work-orders/11111111-1111-1111-1111-111111111111", "")).toBeNull();
  });
});
