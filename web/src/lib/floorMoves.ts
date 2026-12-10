export type FloorMove = "start" | "resume" | "hold" | "close";

/** What dropping a ticket on a Floor lane does. Only the moves the ticket's own buttons already offer; anything else can't be dropped.
 * Resume sends an order with a crew back to In work and one without a crew back to New, so that's the lane it drops on. */
export function floorMove(status: string, lane: string, hasCrew = true): FloorMove | null {
  if (lane === "new") return status === "On hold" && !hasCrew ? "resume" : null;
  if (lane === "work") return status === "New" ? "start" : status === "On hold" && hasCrew ? "resume" : null;
  if (lane === "hold") return status === "New" || status === "In work" ? "hold" : null;
  if (lane === "closed") return ["New", "In work", "On hold"].includes(status) ? "close" : null;
  return null;
}
