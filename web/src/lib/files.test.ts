import { describe, expect, it } from "vitest";
import { fmtSize, typeBadge, editable } from "./files";

describe("file helpers", () => {
  it("sizes read like Explorer", () => {
    expect(fmtSize(512)).toBe("512 B");
    expect(fmtSize(2048)).toBe("2.0 KB");
    expect(fmtSize(5 * 1024 * 1024)).toBe("5.0 MB");
  });
  it("badges come from the extension, not a guess", () => {
    expect(typeBadge("XLSX")).toEqual({ label: "xlsx", tone: "sheet" });
    expect(typeBadge("")).toEqual({ label: "file", tone: "other" });
    expect(typeBadge("pdf").tone).toBe("pdf");
  });
  it("only office files open in the editor", () => {
    expect(editable("docx")).toBe(true);
    expect(editable("pdf")).toBe(false);
  });
});
