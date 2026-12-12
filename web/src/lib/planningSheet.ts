/** The planning workbooks, as the app shows them. Same columns and formulas as the Excel templates. */

export type SheetCell = {
  col: number; colSpan: number; rowSpan: number; kind: string; text: string; fill: string | null;
  bold: boolean; italic: boolean; options: string[] | null; min: number | null; max: number | null; date: boolean;
};
export type SheetRow = { number: number; cells: SheetCell[] };
export type SheetPage = {
  name: string; title: string; landscape: boolean; widths: number[]; rows: SheetRow[];
  gridFirst: number | null; gridLast: number | null; canAdd: boolean;
};
export type SheetInput = { sheet: string; row: number; col: number; value: string | null };
export type SheetGrid = { sheet: string; rows: number };

/** Conditional colors from the workbooks: the same words the sheets paint green, amber or red. */
export function sheetTone(text: string): "good" | "warn" | "bad" | null {
  const t = text.trim();
  if (t === "H" || t === "NOT OK" || t === "Not acceptable" || t === "No go" || t === "At risk" || t === "NO") return "bad";
  if (t === "M" || t === "Conditional" || t === "Go with actions" || t === "In progress" || t === "Open") return "warn";
  if (t === "L" || t === "OK" || t === "Acceptable" || t === "Complete" || t === "Done" || t === "Go" || t === "YES" || t === "ALL OK") return "good";
  return null;
}

/** Workbook dates are MM/dd/yyyy. The date box wants yyyy-mm-dd. Blank stays blank. */
export function toDateInput(text: string): string {
  const m = text.trim().match(/^(\d{1,2})\/(\d{1,2})\/(\d{4})$/);
  if (!m) return /^\d{4}-\d{2}-\d{2}$/.test(text.trim()) ? text.trim() : "";
  return `${m[3]}-${m[1].padStart(2, "0")}-${m[2].padStart(2, "0")}`;
}
export function fromDateInput(iso: string): string {
  const m = iso.match(/^(\d{4})-(\d{2})-(\d{2})$/);
  return m ? `${m[2]}/${m[3]}/${m[1]}` : "";
}

export function collect(sheets: SheetPage[]): { inputs: SheetInput[]; grids: SheetGrid[] } {
  const inputs: SheetInput[] = [];
  const grids: SheetGrid[] = [];
  for (const s of sheets) {
    if (s.canAdd && s.gridFirst != null && s.gridLast != null) grids.push({ sheet: s.name, rows: s.gridLast - s.gridFirst + 1 });
    for (const row of s.rows) for (const c of row.cells) if (c.kind === "input") inputs.push({ sheet: s.name, row: row.number, col: c.col, value: c.text.trim() ? c.text : null });
  }
  return { inputs, grids };
}

function shift(row: SheetRow, by: number): SheetRow {
  return { ...row, number: row.number + by };
}

/** A new blank row at the bottom of an addable grid, with the same columns. One row is always kept. */
export function addGridRow(sheet: SheetPage): SheetPage {
  if (!sheet.canAdd || sheet.gridFirst == null || sheet.gridLast == null) return sheet;
  const last = sheet.rows.find((r) => r.number === sheet.gridLast);
  if (!last) return sheet;
  const blank: SheetRow = { number: last.number + 1, cells: last.cells.map((c) => ({ ...c, text: c.kind === "input" || c.kind === "calc" ? "" : c.text })) };
  const rows = sheet.rows.flatMap((r) => (r.number < sheet.gridLast! ? [r] : r.number === sheet.gridLast ? [r, blank] : [shift(r, 1)]));
  return { ...sheet, rows, gridLast: sheet.gridLast + 1 };
}

export function removeGridRow(sheet: SheetPage, rowNumber: number): SheetPage {
  if (!sheet.canAdd || sheet.gridFirst == null || sheet.gridLast == null) return sheet;
  if (sheet.gridLast <= sheet.gridFirst) return sheet;
  if (rowNumber < sheet.gridFirst || rowNumber > sheet.gridLast) return sheet;
  const rows = sheet.rows.filter((r) => r.number !== rowNumber).map((r) => (r.number > rowNumber ? shift(r, -1) : r));
  return { ...sheet, rows, gridLast: sheet.gridLast - 1 };
}

/** Severity and Class columns on the FMEA grid, in the workbook's order. */
const FMEA_SEVERITY = 5;
const FMEA_CLASS = 6;

export function setCell(sheet: SheetPage, rowNumber: number, col: number, text: string): SheetPage {
  const fillCc = /fmea/i.test(sheet.name) && col === FMEA_SEVERITY && (text.trim() === "9" || text.trim() === "10");
  return {
    ...sheet,
    rows: sheet.rows.map((r) => r.number !== rowNumber ? r : {
      ...r,
      cells: r.cells.map((c) => {
        if (c.col === col) return { ...c, text };
        if (fillCc && c.col === FMEA_CLASS) return { ...c, text: "CC" };
        return c;
      }),
    }),
  };
}
