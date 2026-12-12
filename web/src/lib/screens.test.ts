import { describe, expect, it } from "vitest";
import { findScreens } from "./screens";

const all = () => true;

describe("findScreens", () => {
  it("finds sub-screens by name or extra words", () => {
    expect(findScreens("drawings", all).map((h) => h.path)).toContain("/engineering/drawings");
    expect(findScreens("gauges", all).map((h) => h.path)).toEqual(["/engineering/calibration"]);
    expect(findScreens("new work", all)[0].path).toBe("/work-orders/new");
  });

  it("puts names that start with the text first", () => {
    expect(findScreens("filled", all)[0].title).toBe("Filled forms");
  });

  it("hides screens the person can't open", () => {
    const only = (p: string) => p === "wo.view";
    expect(findScreens("calibration", only)).toEqual([]);
    expect(findScreens("admin users", only)).toEqual([]);
    expect(findScreens("ncr", only)).toEqual([]);
    expect(findScreens("ncr", all).map((h) => h.path)).toContain("/m/ncr");
  });

  it("checks the same permission as the screen's route", () => {
    const reportsOnly = (p: string) => p === "reports.view";
    expect(findScreens("work order", reportsOnly).map((h) => h.path)).toEqual(["/reports/work-orders"]);
    expect(findScreens("files", reportsOnly)).toEqual([]);
  });

  it("opens NetSuite from system settings or roles", () => {
    expect(findScreens("netsuite", (p) => p === "settings.manage").map((h) => h.path)).toContain("/admin/netsuite");
    expect(findScreens("netsuite", (p) => p === "roles.manage").map((h) => h.path)).toContain("/admin/netsuite");
    expect(findScreens("netsuite", (p) => p === "erp.view")).toEqual([]);
  });

  it("offers the Quality Dashboard to anyone who can view NCRs, inspections or work orders", () => {
    expect(findScreens("quality dash", (p) => p === "inspections.view").map((h) => h.path)).toEqual(["/quality"]);
    expect(findScreens("quality dash", (p) => p === "reports.view")).toEqual([]);
  });

  it("lists each screen once", () => {
    const paths = findScreens("inspection", all).map((h) => h.path);
    expect(new Set(paths).size).toBe(paths.length);
  });

  it("returns nothing for blank text", () => {
    expect(findScreens("  ", all)).toEqual([]);
  });

  it("groups matching screens by module", () => {
    expect(findScreens("time", all).map((h) => `${h.detail}: ${h.title}`)).toEqual([
      "Shop Floor: Time",
      "Reports: Time reports",
    ]);
  });
});
