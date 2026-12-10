/** ANSI/ASQ Z1.4 (ISO 2859-1) single sampling, normal inspection. A lookup only: people still type or change the numbers. */
export const AQLS = ["0.065", "0.10", "0.15", "0.25", "0.40", "0.65", "1.0", "1.5", "2.5", "4.0", "6.5"] as const;
export const LEVELS = ["I", "II", "III"] as const;
export type Level = (typeof LEVELS)[number];

const LETTERS = "ABCDEFGHJKLMNPQR";
const SAMPLES = [2, 3, 5, 8, 13, 20, 32, 50, 80, 125, 200, 315, 500, 800, 1250, 2000];
// Table I: largest lot size in each band, and the code letter index for levels I, II and III.
const BANDS: [number, number, number, number][] = [
  [8, 0, 0, 1], [15, 0, 1, 2], [25, 1, 2, 3], [50, 2, 3, 4], [90, 2, 4, 5], [150, 3, 5, 6], [280, 4, 6, 7],
  [500, 5, 7, 8], [1200, 6, 8, 9], [3200, 7, 9, 10], [10000, 8, 10, 11], [35000, 9, 11, 12],
  [150000, 10, 12, 13], [500000, 11, 13, 14], [Infinity, 12, 14, 15],
];
// Table II-A runs in diagonals: letter step + AQL step picks the accept number. 15 is an up arrow, 16 a down arrow.
const ACCEPT: Record<number, number> = { 14: 0, 17: 1, 18: 2, 19: 3, 20: 5, 21: 7, 22: 10, 23: 14, 24: 21 };
const AQL_STEP = 4; // 0.065 is the fifth column of Table II-A (0.010 is the first).

export type AqlPlan = { letter: string; sampleSize: number; accept: number; reject: number; inspectAll: boolean };

export function codeLetter(lotSize: number, level: Level): number {
  const band = BANDS.find((b) => lotSize <= b[0])!;
  return band[1 + LEVELS.indexOf(level)];
}

/** The sampling plan for a lot, or null when the lot size or AQL is not usable. */
export function aqlPlan(lotSize: number, aql: string, level: Level = "II"): AqlPlan | null {
  const j = AQLS.indexOf(aql as (typeof AQLS)[number]);
  if (!Number.isInteger(lotSize) || lotSize < 2 || j < 0) return null;
  let i = codeLetter(lotSize, level);
  const k = i + j + AQL_STEP;
  if (k <= 14) i = 14 - j - AQL_STEP;
  else if (k === 15) i -= 1;
  else if (k === 16) i += 1;
  else if (k > 24) i = 24 - j - AQL_STEP;
  const accept = ACCEPT[i + j + AQL_STEP];
  const sampleSize = SAMPLES[i];
  return { letter: LETTERS[i], sampleSize, accept, reject: accept + 1, inspectAll: sampleSize >= lotSize };
}
