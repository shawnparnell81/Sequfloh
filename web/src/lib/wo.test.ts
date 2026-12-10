import { describe, expect, it } from "vitest";
import { activeTypesNamed, clock, drawingSource, hasJinboAndSensen, isOverdue, todayYmd, code128, CODE128_PATTERNS, fullWindowFeatures, hours, totalSeconds, typeIdsNamed, typesForNewOrder } from "./wo";

describe("code128", () => {
  it("has a complete, well-formed pattern table", () => {
    expect(CODE128_PATTERNS).toHaveLength(107);
    CODE128_PATTERNS.forEach((p, i) => expect([...p].reduce((a, b) => a + Number(b), 0)).toBe(i === 106 ? 13 : 11));
  });
  it("encodes with start B, checksum and stop", () => {
    // 104 + 48·1 + 42·2 + 42·3 + 17·4 + 18·5 + 19·6 + 35·7 = 879; 879 mod 103 = 55.
    const w = code128("PJJ123C");
    expect(w.slice(0, 6).join("")).toBe("211214");
    expect(w.slice(-13, -7).join("")).toBe(CODE128_PATTERNS[55]);
    expect(w.slice(-7).join("")).toBe("2331112");
    expect(w.length).toBe(6 * 9 + 7); // start, 7 characters, checksum, stop
  });
  it("refuses characters set B can't carry", () => {
    expect(() => code128("A\u00e9")).toThrow();
  });
});

describe("module work order types", () => {
  const types = [
    { id: "fai", name: "FAI", kind: "fai", isActive: true },
    { id: "dev", name: "Development", kind: "standard", isActive: true },
    { id: "photo", name: "Photo", kind: "standard", isActive: true },
    { id: "ins", name: "Inspection request", kind: "standard", isActive: true },
    { id: "rep", name: "Repair", kind: "repair", isActive: true },
    { id: "rew", name: "Rework", kind: "standard", isActive: true },
    { id: "tst", name: "Test", kind: "standard", isActive: true },
    { id: "off", name: "Old FAI", kind: "fai", isActive: false },
  ];
  it("offers only the module kind on New Order, and every active type with no kind", () => {
    expect(typesForNewOrder(types, "fai").map((t) => t.name)).toEqual(["FAI"]);
    expect(typesForNewOrder(types, "repair").map((t) => t.name)).toEqual(["Repair"]);
    expect(typesForNewOrder(types, null).map((t) => t.name)).toEqual(["FAI", "Development", "Photo", "Inspection request", "Repair", "Rework", "Test"]);
    expect(typesForNewOrder(types, "").map((t) => t.name)).toEqual(["FAI", "Development", "Photo", "Inspection request", "Repair", "Rework", "Test"]);
    expect(typesForNewOrder(types, " FAI ").map((t) => t.name)).toEqual(["FAI"]);
  });
  it("names the Development type and leaves the other standard types out", () => {
    expect(typeIdsNamed(types, "Development")).toEqual(["dev"]);
    expect(typeIdsNamed(types, " development ")).toEqual(["dev"]);
    expect(typeIdsNamed(types, "Photo")).toEqual(["photo"]);
    expect(typeIdsNamed(types, "")).toEqual([]);
  });
  it("offers only the active Inspection request type when a request becomes a work order", () => {
    const withOff = [...types, { id: "ins-off", name: "Inspection request", kind: "standard", isActive: false }];
    expect(activeTypesNamed(withOff, "Inspection request").map((t) => t.id)).toEqual(["ins"]);
    expect(activeTypesNamed(withOff, " inspection request ").map((t) => t.name)).toEqual(["Inspection request"]);
    expect(activeTypesNamed(withOff, "FAI").map((t) => t.name)).toEqual(["FAI"]);
  });
});

describe("time helpers", () => {
  it("formats clocks and totals", () => {
    expect(clock(3725)).toBe("01:02:05");
    expect(hours(35 * 60)).toBe("35m");
    expect(hours(2.44 * 3600)).toBe("2.4h");
  });
  it("adds running clocks to logged time", () => {
    const now = Date.parse("2026-01-01T10:00:00Z");
    expect(totalSeconds({ loggedSeconds: 60, running: [{ userId: "a", userName: "A", startedAt: "2026-01-01T09:59:00Z" }] }, now)).toBe(120);
  });
  it("asks for a full-screen window", () => {
    expect(fullWindowFeatures(1920, 1040)).toBe("popup=yes,left=0,top=0,width=1920,height=1040");
    expect(fullWindowFeatures(300, 200)).toContain("width=800");
  });
});

describe("due dates", () => {
  it("formats today as a calendar day", () => {
    expect(todayYmd(new Date(2026, 0, 5, 23, 59))).toBe("2026-01-05");
  });
  it("is overdue only when open and due before today", () => {
    const today = "2026-12-09";
    expect(isOverdue({ status: "New", dueDate: "2026-12-08" }, today)).toBe(true);
    expect(isOverdue({ status: "On hold", dueDate: "2026-12-08" }, today)).toBe(true);
    expect(isOverdue({ status: "In progress", dueDate: "2026-12-01" }, today)).toBe(true);
    expect(isOverdue({ status: "In work", dueDate: "2026-12-09" }, today)).toBe(false);
    expect(isOverdue({ status: "Closed", dueDate: "2026-12-01" }, today)).toBe(false);
    expect(isOverdue({ status: "Done", dueDate: "2026-12-01" }, today)).toBe(false);
    expect(isOverdue({ status: "New", dueDate: null }, today)).toBe(false);
  });
});

describe("Jinbo and Sensen drawings", () => {
  it("uses the source label and notices when both are on the part", () => {
    expect(drawingSource({ source: "Jinbo", vendor: "Sensen" })).toBe("Jinbo");
    expect(drawingSource({ vendor: "Sensen" })).toBe("Sensen");
    expect(drawingSource({ vendor: "  " })).toBeNull();
    expect(drawingSource(null)).toBeNull();
    const rows = [{ source: "Jinbo" }, { source: "Sensen" }, { source: null }];
    expect(hasJinboAndSensen(rows)).toBe(true);
    expect(hasJinboAndSensen([{ source: "Jinbo" }, { source: "Jinbo" }])).toBe(false);
    expect(hasJinboAndSensen([{ vendor: "sensen" }, { source: "jinbo" }])).toBe(true);
  });
});
