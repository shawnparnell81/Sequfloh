/**
 * The one place TORQ'D formats dates for people: MM/DD/YYYY with a zero-padded month and day (11/28/2026),
 * on every screen, report, print and PDF view. Stored values are never changed; this is display only.
 */
type D = Date | string | number;
const toDate = (d: D) => (d instanceof Date ? d : new Date(d));
const pad = (n: number) => String(n).padStart(2, "0");

/** 11/28/2026 */
export function fmtDay(d: D): string {
  const x = toDate(d);
  if (Number.isNaN(x.getTime())) return "";
  return `${pad(x.getMonth() + 1)}/${pad(x.getDate())}/${x.getFullYear()}`;
}

/** 8:05 PM */
export function fmtTime(d: D): string {
  const x = toDate(d);
  if (Number.isNaN(x.getTime())) return "";
  const h = x.getHours() % 12 || 12;
  return `${h}:${pad(x.getMinutes())} ${x.getHours() < 12 ? "AM" : "PM"}`;
}

/** 11/28/2026 8:05 PM */
export function fmtDateTime(d: D): string {
  const x = toDate(d);
  if (Number.isNaN(x.getTime())) return "";
  return `${fmtDay(x)} ${fmtTime(x)}`;
}

const WEEKDAYS = ["Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday"];
/** Saturday 11/28/2026, or Sat 11/28/2026 when short. */
export function fmtWeekdayDay(d: D, short = false): string {
  const x = toDate(d);
  if (Number.isNaN(x.getTime())) return "";
  const w = WEEKDAYS[x.getDay()];
  return `${short ? w.slice(0, 3) : w} ${fmtDay(x)}`;
}

/** A "2026-11-24" calendar-day key (from the server or a date input) as 11/24/2026, without time-zone shifts. */
export function fmtYmd(ymd: string): string {
  const m = /^(\d{4})-(\d{2})-(\d{2})/.exec(ymd);
  return m ? `${m[2]}/${m[3]}/${m[1]}` : ymd;
}
