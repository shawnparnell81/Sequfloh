import { describe, expect, it } from "vitest";
import { parseCommand, verbFits } from "./commands";

describe("Ctrl K commands", () => {
  it("reads the verb and the order typed after it", () => {
    expect(parseCommand("close WO-1234")).toEqual({ verb: "close", target: "WO-1234" });
    expect(parseCommand("Clock on  1234")).toEqual({ verb: "start", target: "1234" });
    expect(parseCommand("clockoff WO-9")).toEqual({ verb: "stop", target: "WO-9" });
    expect(parseCommand("print WO-1")).toEqual({ verb: "print", target: "WO-1" });
  });
  it("leaves plain searches alone", () => {
    expect(parseCommand("close")).toBeNull();
    expect(parseCommand("closeout bracket")).toBeNull();
    expect(parseCommand("WO-1234")).toBeNull();
    expect(parseCommand("holder")).toBeNull();
  });
  it("only offers what the order's buttons would", () => {
    const all = () => true, none = () => false;
    expect(verbFits("close", "On hold", all)).toBe(true);
    expect(verbFits("close", "Closed", all)).toBe(false);
    expect(verbFits("close", "New", none)).toBe(false);
    expect(verbFits("hold", "On hold", all)).toBe(false);
    expect(verbFits("resume", "On hold", all)).toBe(true);
    expect(verbFits("cancel", "Cancelled", all)).toBe(false);
    expect(verbFits("print", "Closed", none)).toBe(true);
  });
});
