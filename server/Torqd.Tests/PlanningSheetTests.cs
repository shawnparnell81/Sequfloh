using ClosedXML.Excel;
using Torqd.Api.Planning;

namespace Torqd.Tests;

/// <summary>The planning forms opened in the app: same sheets and columns as the workbooks, live formulas, rows added and removed.</summary>
public class PlanningSheetTests
{
    static PlanningSheetEngine.Book Book(string kind) => PlanningSheetEngine.Read(PlanningWorkbooks.BlankTemplate(kind)!);
    static PlanningSheetEngine.Sheet Sheet(PlanningSheetEngine.Book book, string name) => book.Sheets.First(s => s.Name == name);
    static string Text(PlanningSheetEngine.Sheet sheet, int row, int col) =>
        sheet.Rows.FirstOrDefault(r => r.Number == row)?.Cells.FirstOrDefault(c => c.Col == col)?.Text ?? "";

    [Fact]
    public void Pfmea_sheet_keeps_the_workbook_columns_and_leaves_rpn_blank()
    {
        var s = Sheet(Book("pfmea"), "PFMEA");
        Assert.True(s.CanAdd);
        Assert.NotNull(s.GridFirst);
        var headers = s.Rows.First(r => r.Number == s.GridFirst - 1).Cells.Select(c => c.Text).ToArray();
        Assert.Equal(["Op / process step", "Requirement", "Failure mode", "Effect", "S", "Class", "Cause", "Prevention controls", "O", "Detection controls", "D", "RPN", "AP", "Recommended action / owner / date"], headers);
        Assert.Equal("", Text(s, s.GridFirst!.Value, 12));
        Assert.Equal("", Text(s, s.GridFirst.Value, 5));
    }

    [Fact]
    public void Pfmea_rpn_and_action_priority_follow_the_workbook_formula()
    {
        var blank = PlanningWorkbooks.BlankTemplate("pfmea")!;
        var view = PlanningSheetEngine.Read(blank);
        var s = Sheet(view, "PFMEA");
        var row = s.GridFirst!.Value;
        var filled = PlanningSheetEngine.Fill(blank, null, [
            new("PFMEA", row, 5, "9"), new("PFMEA", row, 9, "5"), new("PFMEA", row, 11, "6"),
        ]);
        var after = Sheet(PlanningSheetEngine.Read(filled), "PFMEA");
        Assert.Equal("270", Text(after, row, 12));
        Assert.Equal("H", Text(after, row, 13));
        Assert.Equal("CC", Text(after, row, 6));
        Assert.Equal("input", after.Rows.First(r => r.Number == row).Cells.First(c => c.Col == 6).Kind);
        var chosen = PlanningSheetEngine.Fill(blank, null, [new("PFMEA", row, 5, "9"), new("PFMEA", row, 6, "SC")]);
        Assert.Equal("SC", Text(Sheet(PlanningSheetEngine.Read(chosen), "PFMEA"), row, 6));
        var mild = PlanningSheetEngine.Fill(blank, null, [new("PFMEA", row, 5, "8"), new("PFMEA", row, 6, "SC")]);
        Assert.Equal("SC", Text(Sheet(PlanningSheetEngine.Read(mild), "PFMEA"), row, 6));
        // one rating left blank stays blank; it is not treated as zero
        var partial = PlanningSheetEngine.Fill(blank, null, [new("PFMEA", row, 5, "9"), new("PFMEA", row, 9, "5")]);
        Assert.Equal("", Text(Sheet(PlanningSheetEngine.Read(partial), "PFMEA"), row, 12));
    }

    [Fact]
    public void Adding_and_removing_a_pfmea_row_keeps_the_formula()
    {
        var blank = PlanningWorkbooks.BlankTemplate("pfmea")!;
        var s = Sheet(PlanningSheetEngine.Read(blank), "PFMEA");
        var count = s.GridLast!.Value - s.GridFirst!.Value + 1;
        var added = PlanningSheetEngine.Fill(blank, [new("PFMEA", count + 1)], null);
        var grown = Sheet(PlanningSheetEngine.Read(added), "PFMEA");
        Assert.Equal(count + 1, grown.GridLast!.Value - grown.GridFirst!.Value + 1);
        var row = grown.GridLast.Value;
        var scored = PlanningSheetEngine.Fill(added, [new("PFMEA", count + 1)], [
            new("PFMEA", row, 5, "8"), new("PFMEA", row, 9, "2"), new("PFMEA", row, 11, "2"),
        ]);
        Assert.Equal("32", Text(Sheet(PlanningSheetEngine.Read(scored), "PFMEA"), row, 12));
        Assert.Equal("L", Text(Sheet(PlanningSheetEngine.Read(scored), "PFMEA"), row, 13));
        var shrunk = PlanningSheetEngine.Fill(scored, [new("PFMEA", count)], null);
        Assert.Equal(count, Sheet(PlanningSheetEngine.Read(shrunk), "PFMEA").GridLast!.Value - s.GridFirst.Value + 1);
    }

    [Fact]
    public void Control_plan_columns_match_and_the_count_is_worked_out()
    {
        var s = Sheet(Book("control-plan"), "Control Plan");
        Assert.True(s.CanAdd);
        var headers = s.Rows.First(r => r.Number == s.GridFirst - 1).Cells.Select(c => c.Text).ToArray();
        Assert.Equal(["Part / process no.", "Process name / operation", "Machine, device, jig, tool", "No.", "Product characteristic", "Process characteristic", "Special char. class", "Specification / tolerance", "Evaluation / measurement technique", "Sample size", "Frequency", "Control method", "Reaction plan", "Responsible"], headers);
        var row = s.GridFirst!.Value;
        var filled = PlanningSheetEngine.Fill(PlanningWorkbooks.BlankTemplate("control-plan")!, null, [
            new("Control Plan", row, 5, "OD"), new("Control Plan", row, 7, "SC"),
        ]);
        using var wb = new XLWorkbook(new MemoryStream(filled));
        Assert.Equal(1d, wb.Worksheet("Control Plan").Cell(s.GridLast!.Value + 2, 2).GetDouble());
    }

    [Fact]
    public void Apqp_timing_list_matches_and_days_late_stays_blank_until_a_date_is_typed()
    {
        var s = Sheet(Book("apqp"), "APQP Timing & Gates");
        Assert.True(s.CanAdd);
        var headers = s.Rows.First(r => r.Number == s.GridFirst - 1).Cells.Select(c => c.Text).ToArray();
        Assert.Equal(["Phase", "Deliverable", "Owner", "Planned start", "Planned finish", "Actual finish", "Status", "Days late", "Evidence / link", "Notes"], headers);
        Assert.Equal("Voice of the customer / customer requirements", Text(s, s.GridFirst!.Value, 2));
        Assert.Equal("", Text(s, s.GridFirst.Value, 8));
        var dated = PlanningSheetEngine.Fill(PlanningWorkbooks.BlankTemplate("apqp")!, null, [
            new("APQP Timing & Gates", s.GridFirst.Value, 5, "01/01/2020"),
            new("APQP Timing & Gates", s.GridFirst.Value, 6, "01/11/2020"),
        ]);
        Assert.Equal("10", Text(Sheet(PlanningSheetEngine.Read(dated), "APQP Timing & Gates"), s.GridFirst.Value, 8));
        var gates = Sheet(Book("apqp"), "Gate Reviews");
        Assert.False(gates.CanAdd);
        Assert.Equal("Gate 1: Plan and define", Text(gates, gates.GridFirst!.Value, 1));
        var feasibility = Sheet(Book("apqp"), "Feasibility");
        Assert.Contains("Conclusion", feasibility.Rows.SelectMany(r => r.Cells).Select(c => c.Text));
    }

    [Fact]
    public void Ppap_cover_lists_every_element_in_order()
    {
        var book = Book("ppap");
        Assert.Equal(19, book.Sheets.Count);
        var cover = book.Sheets[0];
        Assert.Equal("00 Cover & Index", cover.Name);
        var labels = new List<string>();
        for (var r = cover.GridFirst!.Value; r <= cover.GridLast!.Value; r++) labels.Add(Text(cover, r, 2));
        Assert.Equal(PlanningRules.Elements.Select(e => e.Label), labels);
        Assert.Contains(book.Sheets, s => s.Name.StartsWith("06") && s.CanAdd);
        Assert.Contains(book.Sheets, s => s.Name.StartsWith("07") && s.CanAdd);
        Assert.Contains(Book("pfmea").Sheets, s => s.Name == "Rating Scales");
        var dim = Sheet(book, book.Sheets.First(s => s.Name.StartsWith("09")).Name);
        var drow = dim.GridFirst!.Value;
        var measured = PlanningSheetEngine.Fill(PlanningWorkbooks.BlankTemplate("ppap")!, null, [
            new(dim.Name, drow, 1, "1"), new(dim.Name, drow, 3, "10"), new(dim.Name, drow, 4, "0.1"), new(dim.Name, drow, 5, "0.1"), new(dim.Name, drow, 6, "10.05"),
        ]);
        Assert.Equal("OK", Text(Sheet(PlanningSheetEngine.Read(measured), dim.Name), drow, 12));
        var cap = book.Sheets.First(s => s.Name.StartsWith("11"));
        var studied = PlanningSheetEngine.Fill(PlanningWorkbooks.BlankTemplate("ppap")!, null, [
            new(cap.Name, 8, 2, "Wall"), new(cap.Name, 9, 2, "10"), new(cap.Name, 10, 2, "12"),
            new(cap.Name, 18, 2, "10.0"), new(cap.Name, 19, 2, "11.0"), new(cap.Name, 20, 2, "12.0"),
        ]);
        var ppk = Text(Sheet(PlanningSheetEngine.Read(studied), cap.Name), 15, 2);
        Assert.False(string.IsNullOrWhiteSpace(ppk));
        Assert.Equal("Not acceptable", Text(Sheet(PlanningSheetEngine.Read(studied), cap.Name), 16, 2));
    }

    [Fact]
    public void A_removed_row_cannot_go_below_one_and_an_unknown_sheet_is_ignored()
    {
        var blank = PlanningWorkbooks.BlankTemplate("pfmea")!;
        var one = PlanningSheetEngine.Fill(blank, [new("PFMEA", 1)], null);
        var sheet = Sheet(PlanningSheetEngine.Read(one), "PFMEA");
        Assert.Equal(1, sheet.GridLast!.Value - sheet.GridFirst!.Value + 1);
        var same = PlanningSheetEngine.Fill(one, [new("Not a sheet", 3)], [new("Not a sheet", 1, 1, "x")]);
        Assert.Equal(1, Sheet(PlanningSheetEngine.Read(same), "PFMEA").GridLast!.Value - sheet.GridFirst.Value + 1);
    }
}
