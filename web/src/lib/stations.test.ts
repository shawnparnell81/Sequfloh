import { describe, expect, it } from "vitest";
import { moduleBar } from "./modules";
import { adminPages, menuOrderStorageKey, moveRail, parseMenuOrder, serializeMenuOrder, stations, titleFor } from "./stations";

describe("top menu", () => {
  const all = () => true;

  it("puts Shop Floor first and lists modules, not every page", () => {
    const bar = moduleBar(all, true, null);
    expect(bar.map((m) => m.label)).toEqual(["Shop Floor", "Quality", "Engineering", "Documents", "Reports", "Admin"]);
    expect(bar[0]).toMatchObject({ path: "/", label: "Shop Floor", landing: "/" });
    expect(bar.flatMap((m) => m.pages.map((p) => p.path))).not.toContain("/inspections");
    expect(bar.find((m) => m.id === "quality")?.pages.some((p) => p.path === "/m/inspection" && p.label === "Inspection")).toBe(true);
    expect(bar.find((m) => m.id === "quality")?.pages.some((p) => p.path === "/m/audits" && p.label === "Audits")).toBe(true);
    expect(moduleBar(all, false, null).some((m) => m.path === "/admin")).toBe(false);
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

  it("moves one item up or down and leaves the ends alone", () => {
    const paths = ["/", "/quality", "/engineering"];
    expect(moveRail(paths, "/quality", -1)).toEqual(["/quality", "/", "/engineering"]);
    expect(moveRail(paths, "/engineering", 1)).toEqual(paths);
    expect(moveRail(paths, "/", -1)).toEqual(paths);
    expect(paths).toEqual(["/", "/quality", "/engineering"]);
  });

  it("opens NetSuite from system settings or roles", () => {
    expect(adminPages.find((a) => a.path === "/admin/netsuite")?.perms).toEqual(["settings.manage", "roles.manage"]);
  });

  it("reads a saved order and drops a hidden path", () => {
    expect(parseMenuOrder(serializeMenuOrder(["/files", "/", "/inspections"]))).toEqual(["/files", "/"]);
    expect(parseMenuOrder(null)).toBeNull();
    expect(parseMenuOrder("not json")).toBeNull();
    expect(parseMenuOrder(JSON.stringify({ paths: ["/inspections"] }))).toBeNull();
    expect(menuOrderStorageKey("u1")).toBe("torqd.menuOrder.u1");
  });
});
