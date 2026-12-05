import { describe, expect, it } from "vitest";
import { numberFromFileName, shouldListDrawings, statusTone } from "./eng";

describe("engineering helpers", () => {
  it("suggests the file name without its extension, unchanged otherwise", () => {
    expect(numberFromFileName("TEST-D100 Rev B.pdf")).toBe("TEST-D100 Rev B");
    expect(numberFromFileName("TEST.D.200.PDF")).toBe("TEST.D.200");
    expect(numberFromFileName("NOEXT")).toBe("NOEXT");
  });
  it("maps statuses to tones", () => {
    expect(statusTone("Released")).toBe("ok");
    expect(statusTone("Superseded")).toBe("off");
    expect(statusTone(null)).toBe("draft");
  });
});

describe("drawings list search", () => {
  it("stays blank on All drawings until something is typed", () => {
    expect(shouldListDrawings("", "")).toBe(false);
    expect(shouldListDrawings("   ", "")).toBe(false);
  });

  it("lists once at least one character is typed, and again after clearing", () => {
    expect(shouldListDrawings("9", "")).toBe(true);
    expect(shouldListDrawings("9213", "")).toBe(true);
    expect(shouldListDrawings("", "")).toBe(false);
  });

  it("still lists a folder's drawings when search is empty", () => {
    expect(shouldListDrawings("", "folder-1")).toBe(true);
    expect(shouldListDrawings("", "none")).toBe(true);
    expect(shouldListDrawings("9213", "folder-1")).toBe(true);
  });
});

