import { describe, expect, it } from "vitest";
import { adminPages, applyRailOrder, defaultRail, menuStations, moveRail, parseMenuOrder, serializeMenuOrder, stations, titleFor } from "./stations";

describe("top menu", () => {
  it("puts Shop Floor first and keeps every other label", () => {
    expect(menuStations().map((s) => s.label)).toEqual([
      "Floor", "My Day", "Quality", "Inspection", "Repair", "NCR", "CAPA", "Complaints", "Suppliers", "Planning", "FAI", "Audits", "Development", "Work Orders",
      "Projects", "Engineering", "Files", "Forms", "Time", "Reports", "Messages",
    ]);
    expect(menuStations()[0]).toMatchObject({ path: "/", label: "Floor", title: "Shop Floor" });
    expect(menuStations().some((s) => s.path === "/inspections")).toBe(false);
    expect(menuStations().some((s) => s.path === "/m/inspection" && s.label === "Inspection")).toBe(true);
  });

  it("keeps the Inspection Requests address and its title", () => {
    const older = stations.find((s) => s.path === "/inspections");
    expect(older?.label).toBe("Inspections");
    expect(older?.title).toBe("Inspection Requests");
    expect(titleFor("/inspections")).toBe("Inspection Requests");
    expect(titleFor("/m/inspection")).toBe("Inspection");
    expect(titleFor("/m/audits")).toBe("Audits");
  });

  it("leaves the station records themselves in their existing order", () => {
    expect(stations.map((s) => s.label)).toEqual([
      "Quality", "Inspection", "Repair", "NCR", "CAPA", "Complaints", "Suppliers", "Planning", "FAI", "Audits", "Development", "My Day", "Floor", "Work Orders", "Inspections",
      "Projects", "Engineering", "Files", "Forms", "Time", "Reports", "Messages",
    ]);
  });

  it("applies a saved order and never brings Inspections back", () => {
    const items = defaultRail(true);
    expect(items.map((s) => s.label)).toEqual([
      "Floor", "My Day", "Quality", "Inspection", "Repair", "NCR", "CAPA", "Complaints", "Suppliers", "Planning", "FAI", "Audits", "Development", "Work Orders",
      "Projects", "Engineering", "Files", "Forms", "Time", "Reports", "Messages", "Admin",
    ]);
    expect(items.find((s) => s.path === "/m/ncr")?.needs).toBe("ncr.view");
    expect(defaultRail(false).some((s) => s.path === "/admin")).toBe(false);
    const custom = applyRailOrder(items, ["/messages", "/admin", "/", "/inspections", "/nope", "/messages"]);
    expect(custom.map((s) => s.path)).toEqual([
      "/messages", "/admin", "/",
      "/my-day", "/quality", "/m/inspection", "/m/repair", "/m/ncr", "/m/capa", "/m/complaints", "/m/suppliers", "/m/apqp", "/m/fai", "/m/audits", "/m/development",
      "/work-orders", "/projects", "/engineering", "/files", "/forms", "/time", "/reports",
    ]);
    expect(custom.some((s) => s.path === "/inspections")).toBe(false);
    expect(applyRailOrder([...items, { path: "/inspections", label: "Inspections" }], null).some((s) => s.path === "/inspections")).toBe(false);
  });

  it("moves one item up or down and leaves the ends alone", () => {
    const paths = ["/", "/m/inspection", "/m/repair"];
    expect(moveRail(paths, "/m/inspection", -1)).toEqual(["/m/inspection", "/", "/m/repair"]);
    expect(moveRail(paths, "/m/repair", 1)).toEqual(paths);
    expect(moveRail(paths, "/", -1)).toEqual(paths);
    expect(paths).toEqual(["/", "/m/inspection", "/m/repair"]);
  });

  it("opens NetSuite from system settings or roles", () => {
    expect(adminPages.find((a) => a.path === "/admin/netsuite")?.perms).toEqual(["settings.manage", "roles.manage"]);
  });

  it("reads a saved order and drops a hidden path", () => {
    expect(parseMenuOrder(serializeMenuOrder(["/files", "/", "/inspections"]))).toEqual(["/files", "/"]);
    expect(parseMenuOrder(null)).toBeNull();
    expect(parseMenuOrder("not json")).toBeNull();
    expect(parseMenuOrder(JSON.stringify({ paths: ["/inspections"] }))).toBeNull();
  });
});
