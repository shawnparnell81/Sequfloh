import { describe, expect, it } from "vitest";
import { folderPaths } from "../pages/eng/WorkInstructions";
import type { WiFolder } from "./eng";

describe("work instruction folder paths", () => {
  it("keeps each folder name exactly, including the space in TST _Work_Instructions", () => {
    const folders: WiFolder[] = [
      { id: "tst", name: "TST _Work_Instructions", parentId: null, workInstructions: 21 },
      { id: "batch", name: "Batch", parentId: "tst", workInstructions: 2 },
      { id: "rpn", name: "RPN_Work_Instructions", parentId: null, workInstructions: 1 },
      { id: "tm", name: "Test_Methods", parentId: null, workInstructions: 3 },
    ];
    const byId = new Map(folderPaths(folders).map((f) => [f.id, f.path]));
    expect(byId.get("tst")).toBe("TST _Work_Instructions");
    expect(byId.get("batch")).toBe("TST _Work_Instructions / Batch");
    expect(byId.get("rpn")).toBe("RPN_Work_Instructions");
    expect(byId.get("tm")).toBe("Test_Methods");
  });
});
