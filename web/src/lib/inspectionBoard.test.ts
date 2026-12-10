import { describe, expect, it } from "vitest";
import { filterInspectionRows, inspectionBoardRows, type OpenInspectionOrder, type OpenInspectionRequest } from "./inspectionBoard";

const csa = "line-csa";
const fuel = "line-fuel";

function order(partial: Partial<OpenInspectionOrder> & Pick<OpenInspectionOrder, "id" | "number">): OpenInspectionOrder {
  return {
    title: "Inspect", typeName: "Inspection request", partNumber: null, productLineId: null, lineName: null, status: "New", createdAt: "2026-12-01T00:00:00Z",
    ...partial,
  };
}

function request(partial: Partial<OpenInspectionRequest> & Pick<OpenInspectionRequest, "id" | "number">): OpenInspectionRequest {
  return {
    reason: null, partNumber: null, inspectionType: null, inspectionResult: null, productLineId: null, lineName: null, status: "Open", createdAt: "2026-12-01T00:00:00Z",
    ...partial,
  };
}

describe("inspection board", () => {
  const orders = [
    order({ id: "wo-4", number: "WO-INS-26-004", title: "Inspect bolt holes for brake line brackets", partNumber: "34TY1142", productLineId: csa, lineName: "CSA", createdAt: "2026-12-02T00:00:00Z" }),
    order({ id: "wo-5", number: "WO-INS-26-005", title: "Inspect bolt holes for brake line brackets", partNumber: "34TY1143", productLineId: csa, lineName: "CSA", status: "New", createdAt: "2026-12-03T00:00:00Z" }),
    order({ id: "wo-7", number: "WO-INS-CSA26-007", title: "Separate by spring batch numbers", partNumber: "CSA-7", productLineId: csa, lineName: "CSA", status: "On hold", createdAt: "2026-12-04T00:00:00Z" }),
    order({ id: "wo-rep", number: "WO-REP-26-001", title: "Repair a strut", typeName: "Repair", productLineId: csa, lineName: "CSA", createdAt: "2026-12-05T00:00:00Z" }),
  ];

  it("shows open Inspection request work orders when the request list is empty", () => {
    const rows = inspectionBoardRows([], orders);
    expect(rows.map((r) => r.number)).toEqual(["WO-INS-26-004", "WO-INS-26-005", "WO-INS-CSA26-007"]);
    expect(rows[0].href).toBe("/work-orders/wo-4");
    expect(rows[0].partNumber).toBe("34TY1142");
    expect(rows[2].status).toBe("On hold");
  });

  it("filters by product line and leaves untyped orders on All", () => {
    const rows = inspectionBoardRows([], orders);
    expect(filterInspectionRows(rows, "", "").map((r) => r.number)).toEqual(["WO-INS-26-004", "WO-INS-26-005", "WO-INS-CSA26-007"]);
    expect(filterInspectionRows(rows, csa, "").map((r) => r.number)).toHaveLength(3);
    expect(filterInspectionRows(rows, fuel, "")).toEqual([]);
    expect(filterInspectionRows(rows, "", "Incoming")).toEqual([]);
    expect(filterInspectionRows(rows, csa, "AQL sampling")).toEqual([]);
  });

  it("keeps a request's sub-type on its work order and does not list the request twice", () => {
    const requests = [
      request({ id: "ir-1", number: "IR-2026-34TY1142", reason: "Incoming lot", inspectionType: "Incoming", inspectionResult: null, productLineId: csa, lineName: "CSA", workOrderId: "wo-4", createdAt: "2026-12-01T00:00:00Z" }),
      request({ id: "ir-2", number: "IR-2026-OTHER", reason: "Customer return", inspectionType: "Customer complaint", productLineId: fuel, lineName: "Fuel Pump", createdAt: "2026-12-06T00:00:00Z" }),
    ];
    const rows = inspectionBoardRows(requests, orders);
    expect(rows.map((r) => r.number)).toEqual(["WO-INS-26-004", "WO-INS-26-005", "WO-INS-CSA26-007", "IR-2026-OTHER"]);
    const linked = rows.find((r) => r.number === "WO-INS-26-004")!;
    expect(linked.inspectionType).toBe("Incoming");
    expect(linked.href).toBe("/work-orders/wo-4");
    expect(filterInspectionRows(rows, "", "Incoming").map((r) => r.number)).toEqual(["WO-INS-26-004"]);
    expect(filterInspectionRows(rows, fuel, "Customer complaint").map((r) => r.number)).toEqual(["IR-2026-OTHER"]);
    expect(filterInspectionRows(rows, csa, "Incoming").map((r) => r.href)).toEqual(["/work-orders/wo-4"]);
    expect(rows.find((r) => r.number === "IR-2026-OTHER")!.href).toBe("/inspections/ir-2");
  });

  it("keeps a site from the request or the work order and leaves it blank when neither has one", () => {
    const rows = inspectionBoardRows(
      [
        request({ id: "ir-1", number: "IR-1", siteName: "Plant A", workOrderId: "wo-4" }),
        request({ id: "ir-2", number: "IR-2", siteName: "Plant B" }),
      ],
      [order({ id: "wo-4", number: "WO-1", siteName: "Plant C" }), order({ id: "wo-5", number: "WO-2" })],
    );
    expect(rows.find((r) => r.number === "WO-1")!.siteName).toBe("Plant C");
    expect(rows.find((r) => r.number === "IR-2")!.siteName).toBe("Plant B");
    expect(rows.find((r) => r.number === "WO-2")!.siteName).toBeNull();
  });
});
