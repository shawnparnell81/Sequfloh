export type WoVerb = "close" | "hold" | "cancel" | "start" | "stop" | "resume" | "print" | "edit";

const VERBS: [RegExp, WoVerb][] = [
  [/^close\s+/i, "close"], [/^hold\s+/i, "hold"], [/^cancel\s+/i, "cancel"], [/^resume\s+/i, "resume"],
  [/^(clock\s*on|start|join)\s+/i, "start"], [/^(clock\s*off|stop)\s+/i, "stop"],
  [/^print\s+/i, "print"], [/^edit\s+/i, "edit"],
];

/** "close WO-1234" → the verb and what was typed after it, or null when the text isn't a command. */
export function parseCommand(text: string): { verb: WoVerb; target: string } | null {
  const t = text.trim();
  for (const [re, verb] of VERBS) {
    const m = t.match(re);
    if (m && t.length > m[0].length) return { verb, target: t.slice(m[0].length).trim() };
  }
  return null;
}

export const VERB_LABEL: Record<WoVerb, string> = {
  close: "Close", hold: "Put on hold", cancel: "Cancel", start: "Clock on", stop: "Clock off", resume: "Resume", print: "Print traveler", edit: "Edit",
};

/** Whether a verb fits an order in this status, with the same rules as the order's own buttons. */
export function verbFits(verb: WoVerb, status: string, can: (perm: string) => boolean): boolean {
  const worker = can("wo.work") || can("wo.edit");
  switch (verb) {
    case "close": return can("wo.close") && ["New", "In work", "On hold"].includes(status);
    case "hold": return worker && ["New", "In work"].includes(status);
    case "resume": return worker && status === "On hold";
    case "cancel": return can("wo.cancel") && !["Closed", "Cancelled"].includes(status);
    case "start": return ["New", "In work"].includes(status);
    case "stop": return status === "In work";
    case "edit": return can("wo.edit");
    case "print": return true;
  }
}
