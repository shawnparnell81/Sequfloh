import { describe, expect, it } from "vitest";
import { batches, editable, fmtSize, isWordDoc, readable, sendInPieces, typeBadge, within } from "./files";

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
    expect(isWordDoc("docx")).toBe(true);
    expect(isWordDoc(".DOC")).toBe(true);
    expect(isWordDoc("xlsx")).toBe(false);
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

describe("sendInPieces", () => {
  type It = { file: Blob; path: string };
  const make = (n: number): It[] => Array.from({ length: n }, (_, i) => ({ file: new Blob(["x".repeat(10)]), path: `CSA Validation/Sub ${i % 3}/VAL-${i}.xlsx` }));
  const fail = (it: It, why: string) => ({ path: it.path, outcome: "invalid", why });

  it("sends all 250 files of a folder in three pieces, each file once", async () => {
    const items = make(250);
    const pieces: number[] = [];
    const seen: string[] = [];
    const out = await sendInPieces(items, { send: async (p) => { pieces.push(p.length); seen.push(...p.map((x) => x.path)); return p.map((x) => ({ path: x.path, outcome: "created" })); }, fail });
    expect(pieces).toEqual([100, 100, 50]);
    expect(seen.sort()).toEqual(items.map((x) => x.path).sort());
    expect(out.filter((r) => r.outcome === "created")).toHaveLength(250);
  });

  it("a file that never finishes reading is named and the rest still go up", async () => {
    const items = make(150);
    const stuck = items[120].file;
    const out = await sendInPieces(items, { checkMs: 20, read: (f) => (f === stuck ? new Promise<Blob | null>(() => {}) : Promise.resolve(f)),
      send: async (p) => p.map((x) => ({ path: x.path, outcome: "created" })), fail });
    expect(out.filter((r) => r.outcome === "created")).toHaveLength(149);
    expect(out.find((r) => r.outcome === "invalid")).toMatchObject({ path: items[120].path, why: "unreadable" });
  });

  it("a piece that fails is split until only the bad file is left", async () => {
    const items = make(130);
    const bad = items[105].path;
    let calls = 0;
    const out = await sendInPieces(items, { send: async (p) => { calls++; if (p.some((x) => x.path === bad)) throw new Error("Failed to fetch"); return p.map((x) => ({ path: x.path, outcome: "created" })); }, fail });
    expect(out.filter((r) => r.outcome === "created")).toHaveLength(129);
    expect(out.filter((r) => r.outcome === "invalid").map((r) => r.path)).toEqual([bad]);
    expect(calls).toBeLessThan(30);
  });

  it("a lost sign-in stops sending and names every file left", async () => {
    const items = make(120);
    let calls = 0;
    const out = await sendInPieces(items, { send: async (p) => { calls++; if (calls > 1) throw Object.assign(new Error("Sign in again."), { status: 401 }); return p.map((x) => ({ path: x.path, outcome: "created" })); }, fail });
    expect(calls).toBe(2);
    expect(out.filter((r) => r.outcome === "created")).toHaveLength(100);
    expect(out.filter((r) => r.outcome === "invalid")).toHaveLength(20);
  });

  it("sends the bytes read into memory, keeping every path", async () => {
    const items = make(3);
    const sent: It[] = [];
    await sendInPieces(items, { send: async (p) => { sent.push(...p); return p.map((x) => ({ path: x.path, outcome: "created" })); }, fail });
    expect(sent.map((x) => x.path)).toEqual(items.map((x) => x.path));
    expect(await sent[0].file.text()).toBe("x".repeat(10));
    expect(sent[0].file).not.toBe(items[0].file);
  });

  it("within falls back when a promise never settles", async () => expect(await within(new Promise<boolean>(() => {}), 10, false)).toBe(false));
});
