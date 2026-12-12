import { describe, expect, it } from "vitest";
import { addGridRow, collect, fromDateInput, removeGridRow, setCell, sheetTone, toDateInput, type SheetPage } from "./planningSheet";

const row = (number: number, kind: string, text: string, col = 1): SheetPage["rows"][number] => ({ number, cells: [{ col, colSpan: 1, rowSpan: 1, kind, text, fill: null, bold: false, italic: false, options: null, min: null, max: null, date: false }] });

function grid(): SheetPage {
  return {
    name: "PFMEA", title: "Process FMEA", landscape: true, widths: [20], canAdd: true, gridFirst: 2, gridLast: 3,
    rows: [row(1, "label", "Op / process step"), row(2, "input", "Turn"), row(3, "input", ""), row(4, "calc", "1")],
  };
}

describe("planning sheets", () => {
  it("paints the workbook's result words and leaves everything else alone", () => {
    expect(sheetTone("H")).toBe("bad");
    expect(sheetTone("NOT OK")).toBe("bad");
    expect(sheetTone("Conditional")).toBe("warn");
    expect(sheetTone("ALL OK")).toBe("good");
    expect(sheetTone("270")).toBeNull();
    expect(sheetTone("")).toBeNull();
  });

  it("keeps a blank date blank and uses the workbook's month/day/year", () => {
    expect(toDateInput("")).toBe("");
    expect(toDateInput("03/07/2026")).toBe("2026-03-07");
    expect(fromDateInput("2026-03-07")).toBe("03/07/2026");
    expect(fromDateInput("")).toBe("");
  });

    it("fills Class with CC when FMEA severity is 9 or 10 and leaves the cell editable", () => {
      const sheet: SheetPage = { ...grid(), rows: [{ number: 2, cells: [row(2, "input", "", 5).cells[0], row(2, "input", "SC", 6).cells[0]] }] };
      const high = setCell(sheet, 2, 5, "9");
      expect(high.rows[0].cells.find((c) => c.col === 6)?.text).toBe("CC");
      expect(high.rows[0].cells.find((c) => c.col === 6)?.kind).toBe("input");
      expect(setCell(high, 2, 6, "SC").rows[0].cells.find((c) => c.col === 6)?.text).toBe("SC");
      expect(setCell(sheet, 2, 5, "8").rows[0].cells.find((c) => c.col === 6)?.text).toBe("SC");
      expect(setCell(sheet, 2, 5, "10").rows[0].cells.find((c) => c.col === 6)?.text).toBe("CC");
    });

    it("adds and removes rows without losing the rows outside the grid", () => {
    const added = addGridRow(grid());
    expect(added.gridLast).toBe(4);
    expect(added.rows.map((r) => r.number)).toEqual([1, 2, 3, 4, 5]);
    expect(added.rows.find((r) => r.number === 4)?.cells[0].text).toBe("");
    expect(added.rows.find((r) => r.number === 5)?.cells[0].kind).toBe("calc");
    const back = removeGridRow(added, 3);
    expect(back.gridLast).toBe(3);
    expect(back.rows.find((r) => r.number === 2)?.cells[0].text).toBe("Turn");
    expect(removeGridRow(grid(), 2).gridLast).toBe(2);
    const typed = setCell(grid(), 2, 1, "Mill");
    expect(collect([typed]).inputs).toEqual([{ sheet: "PFMEA", row: 2, col: 1, value: "Mill" }, { sheet: "PFMEA", row: 3, col: 1, value: null }]);
    expect(collect([typed]).grids).toEqual([{ sheet: "PFMEA", rows: 2 }]);
  });
});
