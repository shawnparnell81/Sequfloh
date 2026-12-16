import { describe, expect, it } from "vitest";
import { columnsToSave, visibleColumns } from "./columns";

const all = [{ key: "number", label: "Number", fixed: true }, { key: "due", label: "Due" }, { key: "time", label: "Time" }];

describe("table columns", () => {
  it("shows everything until someone chooses", () => {
    expect(visibleColumns(all, null)).toEqual(["number", "due", "time"]);
  });
  it("keeps the chosen order and keeps hidden columns hidden", () => {
    const saved = columnsToSave(all, ["time", "number"]);
    expect(visibleColumns(all, saved)).toEqual(["time", "number"]);
  });
  it("shows a column added to the app after the choice was saved", () => {
    const saved = columnsToSave(all.slice(0, 2), ["number"]);
    expect(visibleColumns(all, saved)).toEqual(["number", "time"]);
  });
  it("never hides a fixed column", () => {
    expect(visibleColumns(all, ["due", "-number", "-time"])).toEqual(["due", "number"]);
  });
});
