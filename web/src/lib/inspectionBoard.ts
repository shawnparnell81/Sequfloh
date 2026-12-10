/** Open inspection requests for the Inspection home: the request list plus open "Inspection request" work orders. */

export type OpenInspectionRequest = {
  id: string;
  number: string;
  reason: string | null;
  partNumber: string | null;
  inspectionType: string | null;
  inspectionResult: string | null;
  productLineId?: string | null;
  lineName?: string | null;
  siteName?: string | null;
  status: string;
  workOrderId?: string | null;
  createdAt: string;
};

export type OpenInspectionOrder = {
  id: string;
  number: string;
  title: string;
  typeName: string;
  partNumber: string | null;
  productLineId: string | null;
  lineName: string | null;
  siteName?: string | null;
  status: string;
  createdAt: string;
};

export type InspectionBoardRow = {
  id: string;
  number: string;
  title: string | null;
  partNumber: string | null;
  inspectionType: string | null;
  inspectionResult: string | null;
  productLineId: string | null;
  lineName: string | null;
  siteName: string | null;
  status: string;
  createdAt: string;
  href: string;
};

/** The work order type Shop Floor and My Day label "Inspection request". */
export function isInspectionRequestType(name: string | null | undefined): boolean {
  return (name ?? "").trim().toLowerCase() === "inspection request";
}

/**
 * Rows for All lines / Requests. Work orders of type Inspection request are included under their existing numbers.
 * A request already turned into one of those orders is shown once, as the order, keeping the request's type and result.
 */
export function inspectionBoardRows(requests: OpenInspectionRequest[], orders: OpenInspectionOrder[]): InspectionBoardRow[] {
  const reqByWo = new Map<string, OpenInspectionRequest>();
  for (const r of requests) if (r.workOrderId) reqByWo.set(r.workOrderId, r);
  const seen = new Set<string>();
  const consumed = new Set<string>();
  const fromOrders: InspectionBoardRow[] = [];
  for (const o of orders) {
    if (!isInspectionRequestType(o.typeName) || seen.has(o.id)) continue;
    seen.add(o.id);
    const req = reqByWo.get(o.id);
    if (req) consumed.add(req.id);
    fromOrders.push({
      id: o.id,
      number: o.number,
      title: o.title,
      partNumber: o.partNumber ?? req?.partNumber ?? null,
      inspectionType: req?.inspectionType ?? null,
      inspectionResult: req?.inspectionResult ?? null,
      productLineId: o.productLineId ?? req?.productLineId ?? null,
      lineName: o.lineName ?? req?.lineName ?? null,
      siteName: o.siteName ?? req?.siteName ?? null,
      status: o.status,
      createdAt: o.createdAt,
      href: `/work-orders/${o.id}`,
    });
  }
  const fromReqs: InspectionBoardRow[] = requests.filter((r) => !consumed.has(r.id)).map((r) => ({
    id: r.id,
    number: r.number,
    title: r.reason,
    partNumber: r.partNumber,
    inspectionType: r.inspectionType,
    inspectionResult: r.inspectionResult,
    productLineId: r.productLineId ?? null,
    lineName: r.lineName ?? null,
    siteName: r.siteName ?? null,
    status: r.status,
    createdAt: r.createdAt,
    href: `/inspections/${r.id}`,
  }));
  return [...fromReqs, ...fromOrders].sort((a, b) => a.createdAt.localeCompare(b.createdAt) || a.number.localeCompare(b.number));
}

/** Product line and inspection sub-type. A blank choice means every row. An order with no sub-type stays on All. */
export function filterInspectionRows(rows: InspectionBoardRow[], lineId: string, type: string): InspectionBoardRow[] {
  return rows.filter((r) => (!lineId || r.productLineId === lineId) && (!type || r.inspectionType === type));
}
