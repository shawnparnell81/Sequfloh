import { describe, expect, it, vi } from "vitest";
import { saveToComputer, type SaveEnv } from "./save";

const okFetch = vi.fn(async () => new Response("a,b\n"));

describe("Save to my computer", () => {
  it("opens the native Save dialog with the exact file name where supported", async () => {
    const written: Blob[] = [];
    const picker = vi.fn(async () => ({ createWritable: async () => ({ write: async (b: Blob) => { written.push(b); }, close: async () => undefined }) }));
    const env: SaveEnv = { showSaveFilePicker: picker, fetch: okFetch, download: vi.fn() };
    expect(await saveToComputer("/api/x", "QF-12 Receiving Check.xlsx", env)).toBe("saved");
    expect(picker).toHaveBeenCalledWith({ suggestedName: "QF-12 Receiving Check.xlsx" });
    expect(await written[0].text()).toBe("a,b\n");
    expect(env.download).not.toHaveBeenCalled();
  });
  it("does nothing when the person cancels the dialog", async () => {
    const env: SaveEnv = { showSaveFilePicker: async () => { throw Object.assign(new Error("x"), { name: "AbortError" }); }, fetch: okFetch, download: vi.fn() };
    expect(await saveToComputer("/api/x", "a.xlsx", env)).toBe("cancelled");
    expect(env.download).not.toHaveBeenCalled();
  });
  it("falls back to a normal download under the exact name", async () => {
    const env: SaveEnv = { fetch: okFetch, download: vi.fn() };
    expect(await saveToComputer("/api/x", "Test FAI Form.xlsx", env)).toBe("downloaded");
    expect(env.download).toHaveBeenCalledWith("/api/x", "Test FAI Form.xlsx");
  });
});
