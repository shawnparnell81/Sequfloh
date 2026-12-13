import { describe, expect, it } from "vitest";
import appSource from "../App.tsx?raw";
import { stations } from "./stations";
import { auditsRouteRegistered, homeForPath, migrateMenuOrder, moduleBar, pathsFromSource, registeredPaths, type RouteHome } from "./modules";

/** A type is an AQL inspection when it is AQL or starts with AQL and a space. */
export function isAqlType(type: string | null | undefined): boolean {
  const t = (type ?? "").trim();
  return /^aql$/i.test(t) || /^aql /i.test(t);
}

const all = () => true;
const none = () => false;
const only = (...perms: string[]) => (p: string) => perms.includes(p);
const labels = (can: (p: string) => boolean, id: string) => moduleBar(can, false, null).find((m) => m.id === id)?.pages.map((p) => p.label) ?? [];

describe("module bar", () => {
  it("shows a module only when the person can open one of its pages", () => {
    expect(moduleBar(only("inspections.view"), false, null).map((m) => m.id)).toEqual(["shop", "quality", "engineering"]);
    expect(labels(only("inspections.view"), "quality")).toEqual(["Quality Dashboard", "Inspection"]);
    expect(labels(only("inspections.view"), "shop")).toEqual(["My Day", "Time"]);
    expect(moduleBar(only("inspections.view"), false, null).find((m) => m.id === "shop")?.landing).toBe("/my-day");
    expect(labels(only("wo.view"), "shop")).toEqual(["Floor", "My Day", "Work Orders", "Repair", "Time"]);
    expect(labels(only("wo.view"), "quality")).toEqual(["Quality Dashboard", "FAI"]);
    expect(labels(only("wo.view"), "quality")).not.toContain("NCR");
    expect(labels(only("wo.view"), "quality")).not.toContain("Inspection");
    expect(labels(none, "documents")).toEqual([]);
    expect(moduleBar(none, true, null).some((m) => m.id === "admin")).toBe(true);
    expect(moduleBar(none, false, null).some((m) => m.id === "admin")).toBe(false);
    expect(labels(only("forms.view"), "documents")).toEqual(["Blank forms", "Filled forms", "Built forms", "Records", "Product-line assignments"]);
    expect(labels(only("forms.manage"), "documents")).toEqual(["Template library"]);
    expect(labels(only("chargebacks.view"), "reports")).toEqual(["Chargebacks"]);
    expect(labels(only("reports.view"), "reports")).toEqual(["Monthly", "Time", "Work orders", "Monthly quality"]);
    expect(labels(only("planning.view"), "engineering")).toEqual(["Development", "APQP", "PPAP", "PFMEA", "Control Plans"]);
    expect(labels(only("engineering.view"), "quality")).toContain("Calibration");
    expect(labels(only("engineering.view"), "engineering")).not.toContain("Calibration");
    expect(labels(only("engineering.view"), "documents")).toEqual(expect.arrayContaining(["Procedures", "Master Documents"]));
  });

  it("uses a saved page order and leaves unknown pages in their usual place", () => {
    const labels = moduleBar(only("forms.view"), false, null, "/", "", registeredPaths, { documents: ["/forms/records", "/forms"] })
      .find((m) => m.id === "documents")?.pages.map((p) => p.label);
    expect(labels?.slice(0, 2)).toEqual(["Records", "Blank forms"]);
  });

  it("highlights the module that owns the address", () => {
    const onQuality = moduleBar(all, true, null, "/engineering/calibration");
    expect(onQuality.find((m) => m.on)?.id).toBe("quality");
    expect(onQuality.find((m) => m.id === "quality")?.pages.find((p) => p.on)?.label).toBe("Calibration");
    const validation = moduleBar(all, true, null, "/forms/filled", "?kind=validation");
    expect(validation.find((m) => m.on)?.id).toBe("quality");
    expect(validation.find((m) => m.id === "quality")?.pages.find((p) => p.on)?.path).toBe("/forms/filled?kind=validation");
    const filled = moduleBar(all, true, null, "/forms/filled");
    expect(filled.find((m) => m.on)?.id).toBe("documents");
    expect(filled.find((m) => m.id === "documents")?.pages.find((p) => p.on)?.label).toBe("Filled forms");
  });

  it("puts Audits under Quality for people who can open that page", () => {
    expect(auditsRouteRegistered()).toBe(true);
    expect(registeredPaths).toContain("/m/audits");
    expect(labels(all, "quality")).toContain("Audits");
    expect(labels(only("forms.fill"), "quality")).toContain("Audits");
    expect(labels(only("forms.manage"), "quality")).toContain("Audits");
    expect(labels(only("wo.view"), "quality")).not.toContain("Audits");
    const without = registeredPaths.filter((p) => p !== "/m/audits");
    expect(moduleBar(all, false, null, "/", "", without).find((m) => m.id === "quality")?.pages.map((p) => p.label) ?? []).not.toContain("Audits");
  });

  const homes = new Set<RouteHome>(["shop", "quality", "engineering", "documents", "reports", "admin", "messages", "hidden", "print", "public", "account"]);

  it("gives every registered route exactly one home", () => {
    const fromDisk = pathsFromSource(appSource);
    expect(registeredPaths).toEqual(fromDisk);
    expect(new Set(fromDisk).size).toBe(fromDisk.length);
    for (const path of fromDisk) {
      const home = homeForPath(path);
      expect(home, path).not.toBeNull();
      expect(homes.has(home!), path).toBe(true);
    }
    for (const s of stations) {
      if (!s.phase) continue;
      expect(homeForPath(s.path), s.path).not.toBeNull();
    }
    expect(homeForPath("/engineering/calibration")).toBe("quality");
    expect(homeForPath("/engineering/procedures")).toBe("documents");
    expect(homeForPath("/engineering/master-documents")).toBe("documents");
    expect(homeForPath("/engineering/lines")).toBe("engineering");
    expect(homeForPath("/engineering")).toBe("engineering");
    expect(homeForPath("/m/apqp/:id")).toBe("engineering");
    expect(homeForPath("/m/control-plans/:id")).toBe("engineering");
    expect(homeForPath("/m/scars/:id")).toBe("quality");
    expect(homeForPath("/inspections")).toBe("hidden");
    expect(homeForPath("/inspections/:id")).toBe("hidden");
    expect(homeForPath("/view/wo/:id/traveler")).toBe("print");
    expect(homeForPath("/messages/:id")).toBe("messages");
    expect(homeForPath("/invite/:token")).toBe("public");
    expect(homeForPath("/m/audits")).toBe("quality");
    expect(homeForPath("/")).toBe("shop");
    expect(homeForPath("/admin/users/:id")).toBe("admin");
    expect(homeForPath("/forms/assign/:folder")).toBe("documents");
  });

  it("migrates a saved page order into modules without scrambling it", () => {
    const usual = ["/", "/quality", "/engineering", "/files", "/reports", "/admin"];
    expect(migrateMenuOrder(null, usual)).toEqual(usual);
    expect(migrateMenuOrder(["/messages", "/admin", "/", "/inspections", "/nope", "/messages", "/files"], usual)).toEqual([
      "/admin", "/", "/files", "/quality", "/engineering", "/reports",
    ]);
    expect(migrateMenuOrder(["/m/apqp", "/quality", "/m/inspection", "/my-day"], usual)).toEqual([
      "/engineering", "/quality", "/", "/files", "/reports", "/admin",
    ]);
    const once = migrateMenuOrder(["/files", "/reports", "/"], usual);
    expect(migrateMenuOrder(once, usual)).toEqual(once);
    const noAdmin = ["/", "/quality", "/engineering", "/files", "/reports"];
    expect(migrateMenuOrder(["/admin", "/files", "/inspections"], noAdmin)).toEqual(["/files", "/", "/quality", "/engineering", "/reports"]);
    expect(moduleBar(all, true, ["/reports", "/my-day", "/messages"]).map((m) => m.path)).toEqual([
      "/reports", "/", "/quality", "/engineering", "/files", "/admin",
    ]);
  });
});

describe("AQL inspection type", () => {
  it("treats AQL sampling as AQL and leaves other types alone", () => {
    expect(isAqlType("AQL sampling")).toBe(true);
    expect(isAqlType("AQL")).toBe(true);
    expect(isAqlType("Incoming")).toBe(false);
    expect(isAqlType("")).toBe(false);
    expect(isAqlType(null)).toBe(false);
  });
});
