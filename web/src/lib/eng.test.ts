import { describe, expect, it } from "vitest";
import { numberFromFileName, statusTone } from "./eng";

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
