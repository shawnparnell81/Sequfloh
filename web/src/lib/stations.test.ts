import { describe, expect, it } from "vitest";
import { menuStations, stations, titleFor } from "./stations";

describe("top menu", () => {
  it("hides the older Inspections item and leaves every other item as it is", () => {
    expect(menuStations().map((s) => s.label)).toEqual([
      "Inspection", "Repair", "NCR", "FAI", "Development", "Floor", "Work Orders",
      "Projects", "Engineering", "Files", "Forms", "Time", "Reports", "Messages",
    ]);
    expect(menuStations().some((s) => s.path === "/inspections")).toBe(false);
    expect(menuStations().some((s) => s.path === "/m/inspection" && s.label === "Inspection")).toBe(true);
  });

  it("keeps the Inspection Requests address and its title", () => {
    const older = stations.find((s) => s.path === "/inspections");
    expect(older?.label).toBe("Inspections");
    expect(older?.title).toBe("Inspection Requests");
    expect(titleFor("/inspections")).toBe("Inspection Requests");
    expect(titleFor("/m/inspection")).toBe("Inspection");
  });
});
