import { describe, expect, it } from "vitest";
import { batches, editable, fmtSize, readable, typeBadge } from "./files";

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

describe("batches", () => {
  const f = (size: number, i: number) => ({ file: { size }, path: `p${i}` });
  it("keeps everything, in order, under the file and size caps", () => {
    const items = Array.from({ length: 250 }, (_, i) => f(1024, i));
    const b = batches(items, 50 * 1024 * 1024, 100);
    expect(b.map((x) => x.length)).toEqual([100, 100, 50]);
    expect(b.flat().map((x) => x.path)).toEqual(items.map((x) => x.path));
  });
  it("splits by size and sends an oversized file on its own", () => {
    const MB = 1024 * 1024;
    const b = batches([f(30 * MB, 0), f(30 * MB, 1), f(120 * MB, 2), f(1 * MB, 3)], 50 * MB, 100);
    expect(b.map((x) => x.map((y) => y.path))).toEqual([["p0"], ["p1"], ["p2"], ["p3"]]);
  });
  it("returns nothing for nothing", () => expect(batches([])).toEqual([]));
});

describe("readable", () => {
  it("is true for a file the browser can read", async () => expect(await readable(new Blob(["x"]))).toBe(true));
  it("is false when reading fails", async () => {
    const bad = { slice: () => ({ arrayBuffer: () => Promise.reject(new Error("NotReadableError")) }) } as unknown as Blob;
    expect(await readable(bad)).toBe(false);
  });
});
