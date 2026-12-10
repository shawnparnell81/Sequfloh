import { useEffect, useState } from "react";

/** How many open pages print as a controlled copy (the traveler that rides with the job). */
let controlled = 0;
const listeners = new Set<(n: number) => void>();
const tell = () => listeners.forEach((l) => l(controlled));

/** While a page using this is open, printouts are stamped "Controlled copy" instead of "Uncontrolled when printed". */
export function useControlledCopy() {
  useEffect(() => { controlled++; tell(); return () => { controlled--; tell(); }; }, []);
}

export function useIsControlled(): boolean {
  const [n, setN] = useState(controlled);
  useEffect(() => { listeners.add(setN); setN(controlled); return () => { listeners.delete(setN); }; }, []);
  return n > 0;
}

export type Stamp = { label: string; hint: string; printed: string };

export function stampFor(isControlled: boolean, at: Date, name: string | null | undefined): Stamp {
  const when = at.toLocaleString(undefined, { year: "numeric", month: "short", day: "numeric", hour: "numeric", minute: "2-digit" });
  return {
    label: isControlled ? "CONTROLLED COPY" : "UNCONTROLLED WHEN PRINTED",
    hint: isControlled ? "Keep with the job; scan the QR code for the live record" : "Check TORQ'D for the current revision before use",
    printed: `Printed ${when}${name ? ` by ${name}` : ""}`,
  };
}

const cssString = (s: string) => `"${s.replace(/[\\"]/g, "\\$&").replace(/[\r\n]+/g, " ")}"`;

/** The page-margin rule that prints the stamp below the page content on every page. */
export function stampCss(s: Stamp): string {
  const font = "font: 600 7.5pt Arial, sans-serif; color: #000; vertical-align: top; padding-top: 3mm;";
  return `@page { margin-bottom: 14mm; @bottom-left { content: ${cssString(s.label)}; ${font} font-weight: 800; } @bottom-right { content: ${cssString(`${s.hint} · ${s.printed}`)}; ${font} } }`;
}

/** Forms and workbook files print with their own exact page setup, so they get no stamp. */
export const workbookView = (path: string) => /^\/view\/(form|filled|wo-file)\/|^\/view\/wo\/[^/]+\/form$/.test(path);
