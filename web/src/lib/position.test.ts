import { describe, expect, it } from "vitest";
import { clampPos, isDrag, parsePos } from "./position";

describe("movable Ask button", () => {
  it("stays fully on screen", () => {
    expect(clampPos({ x: 5000, y: -40 }, { w: 120, h: 48 }, { w: 1440, h: 900 })).toEqual({ x: 1312, y: 8 });
  });
  it("restores a saved spot and rejects junk", () => {
    expect(parsePos('{"x":10,"y":20}')).toEqual({ x: 10, y: 20 });
    expect(parsePos("{bad")).toBeNull();
  });
  it("treats a small wiggle as a tap", () => {
    expect(isDrag({ x: 0, y: 0 }, { x: 2, y: 2 })).toBe(false);
    expect(isDrag({ x: 0, y: 0 }, { x: 20, y: 0 })).toBe(true);
  });
});
