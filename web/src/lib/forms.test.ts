import { describe, expect, it } from "vitest";
import { byCategory, filledAtFolder, filledFolderParts, reorder, type FormRow } from "./forms";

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
