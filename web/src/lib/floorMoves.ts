export type FloorMove = "start" | "resume" | "hold" | "close";

/** What dropping a ticket on a Floor lane does. Only the moves the ticket's own buttons already offer; anything else can't be dropped. */
export function floorMove(status: string, lane: string): FloorMove | null {
  if (lane === "work") return status === "New" ? "start" : status === "On hold" ? "resume" : null;
  if (lane === "hold") return status === "New" || status === "In work" ? "hold" : null;
  if (lane === "closed") return ["New", "In work", "On hold"].includes(status) ? "close" : null;
  return null;
}
