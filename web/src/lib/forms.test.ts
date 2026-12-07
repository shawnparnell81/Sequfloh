import { describe, expect, it } from "vitest";
import { assignmentFolder, assignable, byCategory, filledAtFolder, filledFolderParts, fileStem, folderFormCount, formsInFolder, lineAssignmentsInFolder, reorder, withTypedName, type FormRow, type LineAssignments } from "./forms";

const row = (title: string, category: string | null) => ({ id: title, title, category } as FormRow);

describe("forms helpers", () => {
  it("groups by the company's category with uncategorized last", () => {
    const g = byCategory([row("A", null), row("B", "Receiving"), row("C", "Final"), row("D", "Receiving")]);
    expect(g.map(([k]) => k)).toEqual(["Final", "Receiving", "Other forms"]);
    expect(g[1][1].map((r) => r.title)).toEqual(["B", "D"]);
  });
  it("reorders by dropping in front of another row", () => {
    expect(reorder(["a", "b", "c", "d"], "d", "b")).toEqual(["a", "d", "b", "c"]);
    expect(reorder(["a", "b", "c"], "a", "c")).toEqual(["b", "a", "c"]);
    expect(reorder(["a", "b"], "a", "a")).toEqual(["a", "b"]);
  });
});

describe("filled form folders", () => {
  it("strips the Test Data Projects kind folder so Validation opens at the product line", () => {
    expect(filledFolderParts("06_Test_Data_Projects / Validation Documents / Test CSA Validation", "validation")).toEqual(["Test CSA Validation"]);
    expect(filledFolderParts("06_Test_Data_Projects / Validation Documents / Test CSA Validation / 2024", "validation")).toEqual(["Test CSA Validation", "2024"]);
    expect(filledFolderParts("06_Test_Data_Projects / Development_Documents / Test Shock Development", "development")).toEqual(["Test Shock Development"]);
    expect(filledFolderParts("06_Test_Data_Projects / Development_Documents / Legacy / Test Vendor", "development")).toEqual(["Legacy", "Test Vendor"]);
    expect(filledFolderParts("06_Test_Data_Projects / Salt_Spray_Test Reports", "salt-spray")).toEqual([]);
    expect(filledFolderParts("06_Test_Data_Projects / Supplier_Comparisions / A", "supplier")).toEqual(["A"]);
  });

  it("keeps the kind folder when viewing All, and leaves forms with no source folder at the top", () => {
    expect(filledFolderParts("06_Test_Data_Projects / Validation Documents / Test CSA Validation", "")).toEqual(["Validation Documents", "Test CSA Validation"]);
    expect(filledFolderParts("06_Test_Data_Projects", "development")).toBeNull();
    expect(filledFolderParts("06_Test_Data_Projects", "")).toEqual([]);
    expect(filledFolderParts(null, "validation")).toBeNull();
    expect(filledFolderParts("Lot 12", "validation")).toBeNull();
    expect(filledFolderParts("06_Test_Data_Projects / Development_Documents / X", "validation")).toBeNull();
  });

  it("lists exact subfolder names and the forms in the current folder, without inventing folders", () => {
    const rows = [
      { id: "1", reference: "06_Test_Data_Projects / Validation Documents / Test CSA Validation" },
      { id: "2", reference: "06_Test_Data_Projects / Validation Documents / Test CSA Validation / Batch A" },
      { id: "3", reference: "06_Test_Data_Projects / Validation Documents / Test Shock Validation" },
      { id: "4", reference: "06_Test_Data_Projects / Validation Documents" },
      { id: "5", reference: null },
      { id: "6", reference: "Lot 12" },
    ];
    const top = filledAtFolder(rows, "validation", []);
    expect(top.folders).toEqual([
      { name: "Test CSA Validation", count: 2 },
      { name: "Test Shock Validation", count: 1 },
    ]);
    expect(top.forms.map((r) => r.id)).toEqual(["4", "5", "6"]);
    const csa = filledAtFolder(rows, "validation", ["Test CSA Validation"]);
    expect(csa.folders).toEqual([{ name: "Batch A", count: 1 }]);
    expect(csa.forms.map((r) => r.id)).toEqual(["1"]);
  });
});

describe("product-line assignment folders", () => {
  const line = (lineName: string, forms: { id: string; title: string; kind: string }[]): LineAssignments => ({
    lineId: lineName, lineName, isHidden: false,
    forms: forms.map((f) => ({ ...f, isRetired: false, assignedByName: null, assignedAt: "" })),
  });

  it("keeps FAI with Validation and keeps product line names exactly as they are", () => {
    expect(assignable("validation")).toBe(true);
    expect(assignable("fai")).toBe(true);
    expect(assignable("development")).toBe(true);
    expect(assignable("general")).toBe(false);
    expect(assignmentFolder("validation")?.label).toBe("Validation");
    expect(assignmentFolder("development")?.label).toBe("Development");
    expect(assignmentFolder("fai")).toBeNull();
    const lines = [
      line("Test CSA Validation", [{ id: "1", title: "Test Val", kind: "validation" }, { id: "2", title: "Test FAI", kind: "fai" }, { id: "3", title: "Test Dev", kind: "development" }]),
      line("Test Shock Development", [{ id: "4", title: "Test Dev 2", kind: "development" }]),
    ];
    const val = lineAssignmentsInFolder(lines, "validation");
    expect(val.map((l) => l.lineName)).toEqual(["Test CSA Validation", "Test Shock Development"]);
    expect(val[0].forms.map((f) => f.kind)).toEqual(["validation", "fai"]);
    expect(val[1].forms).toEqual([]);
    expect(folderFormCount(lines, "validation")).toBe(2);
    const dev = lineAssignmentsInFolder(lines, "development");
    expect(dev[0].forms.map((f) => f.title)).toEqual(["Test Dev"]);
    expect(dev[1].forms.map((f) => f.title)).toEqual(["Test Dev 2"]);
    expect(folderFormCount(lines, "development")).toBe(2);
    expect(formsInFolder([{ kind: "general" }, { kind: "development" }, { kind: "fai" }], "development").map((f) => f.kind)).toEqual(["development"]);
  });
});

describe("typed file names", () => {
  it("keeps the original extension and uses a blank as the original name", () => {
    expect(fileStem("QF-12 Receiving Check.xlsx")).toBe("QF-12 Receiving Check");
    expect(withTypedName("QF-12 Receiving Check.xlsx", "WO-VAL-2026-001")).toEqual({ name: "WO-VAL-2026-001.xlsx" });
    expect(withTypedName("Sheet.csv", "TRP-2026-001.csv")).toEqual({ name: "TRP-2026-001.csv" });
    expect(withTypedName("Sheet.csv", "  ")).toEqual({ name: "Sheet.csv" });
    expect(withTypedName("Sheet.csv", null)).toEqual({ name: "Sheet.csv" });
  });
  it("refuses only characters Windows does not allow", () => {
    expect(withTypedName("a.xlsx", "WO:VAL").error).toMatch(/\\ \/ :/);
    expect(withTypedName("a.xlsx", "").name).toBe("a.xlsx");
  });
});

