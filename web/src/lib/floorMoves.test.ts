import { describe, expect, it } from "vitest";
import { floorMove } from "./floorMoves";

describe("floor drag and drop", () => {
  it("maps each drop to the button it stands for", () => {
    expect(floorMove("New", "work")).toBe("start");
    expect(floorMove("On hold", "work")).toBe("resume");
    expect(floorMove("In work", "hold")).toBe("hold");
    expect(floorMove("New", "hold")).toBe("hold");
    expect(floorMove("On hold", "closed")).toBe("close");
  });
  it("refuses moves the buttons don't offer", () => {
    expect(floorMove("In work", "work")).toBeNull();
    expect(floorMove("In work", "new")).toBeNull();
    expect(floorMove("On hold", "hold")).toBeNull();
    expect(floorMove("Closed", "work")).toBeNull();
    expect(floorMove("FAI review", "closed")).toBeNull();
  });
});
