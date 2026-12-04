import { describe, expect, it } from "vitest";
import { customRange, DEFAULT_SECTIONS, floorProjects, periodRange, previewCosts, scopeLabel, SECTIONS, type ProjectRow } from "./projects";

describe("chargeback sections", () => {
  it("turns on Sequfloh's default sections and leaves the time log and summaries off", () => {
    expect(DEFAULT_SECTIONS).toContain("signoff");
    expect(DEFAULT_SECTIONS).toContain("crew");
    expect(DEFAULT_SECTIONS).not.toContain("timelog");
    for (const k of ["tests", "attachments", "photos"]) { expect(SECTIONS.some((x) => x.key === k)).toBe(true); expect(DEFAULT_SECTIONS).not.toContain(k); }
    expect(SECTIONS.filter((s) => s.group === "summaries").every((s) => !s.on)).toBe(true);
  });
});

describe("periods", () => {
  it("weeks start on Monday and end before the next Monday", () => {
    const r = periodRange("week", new Date(2026, 10, 28, 15)); // Saturday Nov 28 2026
    expect(r.start.getDay()).toBe(1);
    expect(r.start.getDate()).toBe(23);
    expect((r.end.getTime() - r.start.getTime()) / 86400000).toBeCloseTo(7, 0);
    expect(r.label).toBe("Week of 11/23/2026 – 11/29/2026");
  });
  it("months and custom ranges cover whole days", () => {
    const m = periodRange("month", new Date(2026, 1, 10));
    expect(m.start.getDate()).toBe(1);
    expect(m.end.getMonth()).toBe(2);
    const c = customRange("2026-11-02", "2026-11-04")!;
    expect(c.label).toBe("11/02/2026 – 11/04/2026");
    expect(c.end.getDate()).toBe(5);
    expect(customRange("2026-11-05", "2026-11-04")).toBeNull();
  });
});

describe("cost preview", () => {
  it("leaves labor and the total blank when there's no rate and no other cost", () => {
    expect(previewCosts(3, null, [{ partNumber: "TEST-1", description: null, quantity: 2, unitCost: 5 }], [])).toEqual({ labor: null, partsCost: 10, other: 0, total: null });
    expect(previewCosts(1.5, 50, [{ partNumber: "TEST-1", description: null, quantity: 1, unitCost: null }], [{ description: "Test", amount: 10 }])).toEqual({ labor: 75, partsCost: 0, other: 10, total: 85 });
  });
  it("labels what a report covers", () => {
    expect(scopeLabel({ scope: "project", projectName: "Test Project", periodLabel: null, orders: 3, firstOrder: "TS-0001", workOrderNumber: null })).toBe("Project · Test Project");
    expect(scopeLabel({ scope: "wo", projectName: null, periodLabel: null, orders: 0, firstOrder: null, workOrderNumber: "OLD-123" })).toBe("OLD-123");
  });
});

function row(over: Partial<ProjectRow>): ProjectRow {
  return { id: "p", name: "Test", reference: null, customer: null, status: "Open", createdAt: "2026-12-01T00:00:00Z", createdByName: null, orders: 0, openOrders: 0, totalHours: 0, peopleHours: 0, crewHours: 0, running: 0, costTotal: 0, ...over };
}

describe("shop floor projects", () => {
  it("lists only open projects, with ones that have people on them first", () => {
    const listed = floorProjects([
      row({ id: "c", name: "Closed One", status: "Closed", running: 2 }),
      row({ id: "b", name: "Beta", running: 0 }),
      row({ id: "a", name: "Alpha", running: 1 }),
      row({ id: "x", name: "Cancelled One", status: "Cancelled" }),
    ]);
    expect(listed.map((p) => p.name)).toEqual(["Alpha", "Beta"]);
  });
});
