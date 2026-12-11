using ClosedXML.Excel;

namespace Torqd.Api.Planning;

/// <summary>
/// The complete PPAP workbook: a cover and index, then one sheet for each of the 18 elements in AIAG order, ending with the
/// Part Submission Warrant. Every sheet is a working form: yellow cells are for typing, grey cells are formulas (results,
/// pass/fail, totals, capability), drop-downs where the answer is a choice, and print setup for one page wide.
/// Original layout written for TORQD; it follows the content the AIAG PPAP manual asks for without copying AIAG's forms.
/// The header is filled from the TORQD record; the index tracks which elements are done and which the level requires.
/// </summary>
public static class PpapWorkbook
{
    public record Header(string Number, string PartNumber, string? PartName, string? Revision, string? Customer, int Level, string Reason,
        string? Supplier, string? Drawing, IReadOnlySet<string> Done, IReadOnlyList<string> Required);

    public static byte[] Build(Header h)
    {
        using var wb = new XLWorkbook();
        Cover(wb, h);
        var e = PlanningRules.Elements;
        DocSheet(wb, h, 1, e[0].Label, "Drawings, CAD and specifications for the part, with every characteristic ballooned.",
            [("Document", 30), ("Number", 18), ("Revision", 10), ("Date", 12), ("Ballooned?", 11), ("Notes", 40)], 15, "Yes,No,N/A");
        DocSheet(wb, h, 2, e[1].Label, "Any authorized engineering change not yet on the design record.",
            [("Change number", 18), ("Description", 40), ("Effective date", 13), ("Approved by", 20), ("Incorporated in drawing?", 13), ("Notes", 30)], 12, "Yes,No,N/A");
        DocSheet(wb, h, 3, e[2].Label, "Customer engineering approval or waiver, when the customer requires it.",
            [("Approval / waiver no.", 20), ("Type", 16), ("Approved by", 22), ("Date", 12), ("Expires", 12), ("Notes", 40)], 8, "Approval,Waiver,Deviation,Not required", 2);
        Dfmea(wb, h);
        ProcessFlow(wb, h);
        PfmeaSheet(wb, h);
        ControlPlanSheet(wb, h);
        Msa(wb, h);
        Dimensional(wb, h);
        Material(wb, h);
        Capability(wb, h);
        DocSheet(wb, h, 12, e[11].Label, "Scope and accreditation of each laboratory used for PPAP tests (ISO/IEC 17025 or customer approved).",
            [("Laboratory", 28), ("Internal / external", 14), ("Accreditation", 18), ("Certificate no.", 18), ("Expires", 12), ("Tests covered", 34)], 10, "Internal,External", 2);
        Aar(wb, h);
        DocSheet(wb, h, 14, e[13].Label, "Sample production parts from the significant production run, as the customer requires.",
            [("Sample ID", 14), ("Cavity / mold / line", 18), ("Quantity", 10), ("Shipped date", 12), ("Shipped to", 24), ("Tracking / notes", 36)], 12, null);
        DocSheet(wb, h, 15, e[14].Label, "A master sample kept by the supplier, signed off with the customer.",
            [("Sample ID", 14), ("Location kept", 24), ("Tag / label", 18), ("Retained until", 13), ("Customer sign-off", 20), ("Notes", 32)], 6, null);
        DocSheet(wb, h, 16, e[15].Label, "Part-specific checking aids: fixtures, gauges, templates, with calibration and MSA.",
            [("Aid / gauge ID", 16), ("Description", 30), ("Characteristics checked", 26), ("Last calibrated", 13), ("Next due", 12), ("MSA done?", 10)], 12, "Yes,No,N/A", 5);
        DocSheet(wb, h, 17, e[16].Label, "Each customer-specific requirement that applies, and the evidence it is met.",
            [("Requirement / reference", 30), ("Customer document", 22), ("Evidence", 34), ("Met?", 9), ("Owner", 18), ("Notes", 26)], 15, "Yes,No,N/A", 3);
        Psw(wb, h);
        foreach (var ws in wb.Worksheets) Wb.Lock(ws);
        wb.Worksheet(1).SetTabActive();
        return Wb.Bytes(wb);
    }

    static string Tab(int n, string label) { var s = $"{n:00} {label}"; return s.Length > 31 ? s[..31] : s; }

    static void Block(IXLWorksheet ws, Header h, int lastCol)
    {
        var half = Math.Max(2, (lastCol - 2) / 2);
        Wb.Field(ws, 2, 1, "Part number", h.PartNumber, half - 1);
        Wb.Field(ws, 2, half + 1, "Part name", h.PartName, lastCol - half - 1);
        Wb.Field(ws, 3, 1, "Revision", h.Revision, half - 1);
        Wb.Field(ws, 3, half + 1, "Customer", h.Customer, lastCol - half - 1);
        Wb.Field(ws, 4, 1, "PPAP no.", h.Number, half - 1);
        Wb.Field(ws, 4, half + 1, "Prepared by / date", null, lastCol - half - 1);
    }

    static void Cover(XLWorkbook wb, Header h)
    {
        var ws = Wb.Sheet(wb, "00 Cover & Index", "Production Part Approval Process (PPAP) Workbook", 8, landscape: false);
        Wb.Field(ws, 3, 1, "PPAP no.", h.Number, 2, 2); Wb.Field(ws, 3, 5, "Submission level", h.Level, 3);
        Wb.Field(ws, 4, 1, "Part number", h.PartNumber, 2, 2); Wb.Field(ws, 4, 5, "Revision", h.Revision, 3);
        Wb.Field(ws, 5, 1, "Part name", h.PartName, 2, 2); Wb.Field(ws, 5, 5, "Drawing no.", h.Drawing, 3);
        Wb.Field(ws, 6, 1, "Customer", h.Customer, 2, 2); Wb.Field(ws, 6, 5, "Reason for submission", h.Reason, 3);
        Wb.Field(ws, 7, 1, "Supplier / plant", h.Supplier, 2, 2); Wb.Field(ws, 7, 5, "Submission date", null, 3);
        Wb.List(ws.Range(3, 6, 3, 8), "1", "2", "3", "4", "5");
        Wb.List(ws.Range(6, 6, 6, 8), PlanningRules.Reasons);

        var first = Wb.Grid(ws, 9, [("#", 5), ("Element", 38), ("Required at this level", 14), ("Status", 14), ("Sheet", 22), ("Owner", 16), ("Due", 12), ("Notes", 26)], 18);
        for (var i = 0; i < PlanningRules.Elements.Length; i++)
        {
            var (key, label) = PlanningRules.Elements[i];
            var r = first + i;
            ws.Cell(r, 1).Value = i + 1;
            ws.Cell(r, 2).Value = label;
            ws.Cell(r, 3).Value = h.Required.Contains(key) ? "Required" : "As requested";
            ws.Cell(r, 4).Value = h.Done.Contains(key) ? "Complete" : "Open";
            var tab = Tab(i + 1, label);
            ws.Cell(r, 5).FormulaA1 = $"HYPERLINK(\"#'{tab}'!A1\",\"Open sheet\")";
            ws.Cell(r, 5).Style.Font.FontColor = XLColor.Blue; ws.Cell(r, 5).Style.Font.Underline = XLFontUnderlineValues.Single;
            foreach (var c in new[] { 1, 2, 3, 5 }) ws.Cell(r, c).Style.Protection.Locked = true;
            ws.Range(r, 1, r, 3).Style.Fill.BackgroundColor = XLColor.White;
        }
        Wb.List(ws.Range(first, 4, first + 17, 4), "Open", "In progress", "Complete", "N/A");
        var cf = ws.Range(first, 4, first + 17, 4).AddConditionalFormat();
        cf.WhenEquals("\"Complete\"").Fill.SetBackgroundColor(Wb.Good);
        ws.Range(first, 4, first + 17, 4).AddConditionalFormat().WhenEquals("\"Open\"").Fill.SetBackgroundColor(Wb.Warn);

        var s = first + 19;
        ws.Cell(s, 2).Value = "Required elements complete";
        ws.Cell(s, 3).FormulaA1 = $"COUNTIFS(C{first}:C{first + 17},\"Required\",D{first}:D{first + 17},\"Complete\")&\" of \"&COUNTIF(C{first}:C{first + 17},\"Required\")";
        ws.Cell(s + 1, 2).Value = "Ready to submit";
        ws.Cell(s + 1, 3).FormulaA1 = $"IF(COUNTIFS(C{first}:C{first + 17},\"Required\",D{first}:D{first + 17},\"<>Complete\",D{first}:D{first + 17},\"<>N/A\")=0,\"YES\",\"NO\")";
        Wb.Calc(ws.Range(s, 3, s + 1, 4)); ws.Range(s, 3, s, 4).Merge(); ws.Range(s + 1, 3, s + 1, 4).Merge();
        ws.Range(s, 2, s + 1, 2).Style.Font.Bold = true;
        ws.Cell(s + 1, 3).AddConditionalFormat().WhenEquals("\"YES\"").Fill.SetBackgroundColor(Wb.Good);
        ws.Cell(s + 1, 3).AddConditionalFormat().WhenEquals("\"NO\"").Fill.SetBackgroundColor(Wb.Bad);
        ws.Cell(s + 3, 1).Value = "Yellow cells are for typing. Grey cells are worked out. Each element has its own sheet; the Status column above is what the PSW summary reads.";
        ws.Range(s + 3, 1, s + 3, 8).Merge().Style.Font.Italic = true;
    }

    /// <summary>A records-style element: purpose, a document list and a completion check.</summary>
    static void DocSheet(XLWorkbook wb, Header h, int n, string label, string purpose, (string, double)[] cols, int rows, string? listForCol, int listCol = 5)
    {
        var last = cols.Length;
        var ws = Wb.Sheet(wb, Tab(n, label), $"Element {n}: {label}", last);
        Block(ws, h, last);
        ws.Cell(6, 1).Value = purpose; ws.Range(6, 1, 6, last).Merge().Style.Font.Italic = true;
        var first = Wb.Grid(ws, 8, cols, rows);
        if (listForCol is not null) Wb.List(ws.Range(first, listCol, first + rows - 1, listCol), listForCol.Split(','));
        var end = first + rows;
        ws.Cell(end + 1, 1).Value = "Entries";
        ws.Cell(end + 1, 2).FormulaA1 = $"COUNTA(A{first}:A{end - 1})";
        Wb.Calc(ws.Range(end + 1, 2, end + 1, 2));
        Wb.Signature(ws, end + 3, last, "Prepared by", "Approved by");
    }

    static void Dfmea(XLWorkbook wb, Header h)
    {
        var ws = Wb.Sheet(wb, Tab(4, PlanningRules.Elements[3].Label), "Element 4: Design FMEA", 14);
        Block(ws, h, 14);
        ws.Cell(6, 1).Value = "Needed when the supplier is design responsible. Otherwise mark this element N/A on the index.";
        ws.Range(6, 1, 6, 14).Merge().Style.Font.Italic = true;
        RiskGrid(ws, 8, [("Item / function", 22), ("Requirement", 20), ("Failure mode", 22), ("Effect", 22)], 20);
    }

    internal static void PfmeaSheet(XLWorkbook wb, Header h, IReadOnlyList<object?[]>? data = null, string? tab = null)
    {
        var ws = Wb.Sheet(wb, tab ?? Tab(6, PlanningRules.Elements[5].Label), tab is null ? "Element 6: Process FMEA" : "Process FMEA", 14);
        Block(ws, h, 14);
        ws.Cell(6, 1).Value = "One row per failure chain. RPN and action priority work themselves out from S, O and D. Severity 9-10 is a critical characteristic (CC).";
        ws.Range(6, 1, 6, 14).Merge().Style.Font.Italic = true;
        RiskGrid(ws, 8, [("Op / process step", 20), ("Requirement", 20), ("Failure mode", 22), ("Effect", 22)], 30, data);
    }

    /// <summary>The FMEA grid shared by DFMEA and PFMEA: S, O, D with drop-downs, RPN and AIAG-VDA action priority as formulas.</summary>
    internal static void RiskGrid(IXLWorksheet ws, int row, (string, double)[] lead, int rows, IReadOnlyList<object?[]>? data = null)
    {
        var cols = lead.Concat(new (string, double)[]
        {
            ("S", 5), ("Class", 7), ("Cause", 22), ("Prevention controls", 20), ("O", 5), ("Detection controls", 20), ("D", 5),
            ("RPN", 7), ("AP", 6), ("Recommended action / owner / date", 30),
        }).ToArray();
        rows = Math.Max(rows, (data?.Count ?? 0) + 10);
        var first = Wb.Grid(ws, row, cols, rows, data);
        int S = 5, C = 6, O = 9, D = 11, R = 12, A = 13;
        var last = first + rows - 1;
        Wb.Whole(ws.Range(first, S, last, S), 1, 10); Wb.Whole(ws.Range(first, O, last, O), 1, 10); Wb.Whole(ws.Range(first, D, last, D), 1, 10);
        Wb.List(ws.Range(first, C, last, C), "", "SC", "CC");
        for (var r = first; r <= last; r++)
        {
            string s = $"E{r}", o = $"I{r}", d = $"K{r}";
            ws.Cell(r, R).FormulaA1 = $"IF(COUNT({s},{o},{d})=3,{s}*{o}*{d},\"\")";
            ws.Cell(r, A).FormulaA1 =
                $"IF(COUNT({s},{o},{d})<3,\"\"," +
                $"IF({s}>=9,IF(OR({o}>=4,AND({o}>=2,{d}>=5)),\"H\",IF(OR({o}>=2,{d}>=7),\"M\",\"L\"))," +
                $"IF({s}>=7,IF(OR({o}>=6,AND({o}>=4,{d}>=5)),\"H\",IF(OR({o}>=4,{d}>=7),\"M\",\"L\"))," +
                $"IF({s}>=4,IF(AND({o}>=8,{d}>=5),\"H\",IF(OR({o}>=6,AND({o}>=4,{d}>=7)),\"M\",\"L\"))," +
                $"IF(AND({o}>=8,{d}>=7),\"M\",\"L\")))))";
        }
        Wb.Calc(ws.Range(first, R, last, A));
        var ap = ws.Range(first, A, last, A);
        ap.AddConditionalFormat().WhenEquals("\"H\"").Fill.SetBackgroundColor(Wb.Bad);
        ap.AddConditionalFormat().WhenEquals("\"M\"").Fill.SetBackgroundColor(Wb.Warn);
        ap.AddConditionalFormat().WhenEquals("\"L\"").Fill.SetBackgroundColor(Wb.Good);
        ws.Range(first, S, last, S).AddConditionalFormat().WhenGreaterThan(8).Fill.SetBackgroundColor(Wb.Bad);
        var s2 = last + 2;
        ws.Cell(s2, 1).Value = "High priority"; ws.Cell(s2, 2).FormulaA1 = $"COUNTIF(M{first}:M{last},\"H\")";
        ws.Cell(s2 + 1, 1).Value = "Severity 9-10"; ws.Cell(s2 + 1, 2).FormulaA1 = $"COUNTIF(E{first}:E{last},\">=9\")";
        ws.Cell(s2 + 2, 1).Value = "Highest RPN"; ws.Cell(s2 + 2, 2).FormulaA1 = $"IF(COUNT(L{first}:L{last})=0,\"\",MAX(L{first}:L{last}))";
        ws.Range(s2, 1, s2 + 2, 1).Style.Font.Bold = true;
        Wb.Calc(ws.Range(s2, 2, s2 + 2, 2));
        ws.SetAutoFilter(true);
        ws.Range(row, 1, last, cols.Length).SetAutoFilter();
    }

    static void ProcessFlow(XLWorkbook wb, Header h)
    {
        var ws = Wb.Sheet(wb, Tab(5, PlanningRules.Elements[4].Label), "Element 5: Process Flow Diagram", 9);
        Block(ws, h, 9);
        ws.Cell(6, 1).Value = "Every step from receiving to shipping, in order. Step types: Operation, Inspection, Transport, Storage, Delay, Rework. Numbers here match the PFMEA and control plan.";
        ws.Range(6, 1, 6, 9).Merge().Style.Font.Italic = true;
        var first = Wb.Grid(ws, 8, [("Op no.", 8), ("Step type", 12), ("Symbol", 7), ("Process step", 30), ("Machine / tool", 20), ("Product characteristics", 26), ("Process characteristics", 26), ("Special char.", 9), ("Notes", 24)], 30);
        var last = first + 29;
        Wb.List(ws.Range(first, 2, last, 2), "Operation", "Inspection", "Transport", "Storage", "Delay", "Rework");
        Wb.List(ws.Range(first, 8, last, 8), "", "SC", "CC");
        for (var r = first; r <= last; r++)
            ws.Cell(r, 3).FormulaA1 = $"IF(B{r}=\"\",\"\",CHOOSE(MATCH(B{r},{{\"Operation\",\"Inspection\",\"Transport\",\"Storage\",\"Delay\",\"Rework\"}},0),\"○\",\"□\",\"→\",\"▽\",\"D\",\"↺\"))";
        Wb.Calc(ws.Range(first, 3, last, 3));
        ws.Range(first, 3, last, 3).Style.Font.FontSize = 14;
        Wb.Signature(ws, last + 2, 9, "Prepared by", "Approved by");
    }

    internal static void ControlPlanSheet(XLWorkbook wb, Header h, IReadOnlyList<object?[]>? data = null, string? tab = null, string? phase = null, string? cpNumber = null)
    {
        var ws = Wb.Sheet(wb, tab ?? Tab(7, PlanningRules.Elements[6].Label), tab is null ? "Element 7: Control Plan" : "Control Plan", 14);
        Wb.Field(ws, 2, 1, "Phase", phase ?? "Production", 2); Wb.List(ws.Range(2, 2, 2, 3), "Prototype", "Pre-launch", "Production");
        Wb.Field(ws, 2, 4, "Control plan no.", cpNumber, 3); Wb.Field(ws, 2, 8, "Key contact / phone", null, 3); Wb.Field(ws, 2, 12, "Date (orig.)", null, 2);
        Wb.Field(ws, 3, 1, "Part no. / rev", $"{h.PartNumber} {h.Revision}".Trim(), 2); Wb.Field(ws, 3, 4, "Part name", h.PartName, 3);
        Wb.Field(ws, 3, 8, "Core team", null, 3); Wb.Field(ws, 3, 12, "Date (rev.)", null, 2);
        Wb.Field(ws, 4, 1, "Supplier / plant", h.Supplier, 2); Wb.Field(ws, 4, 4, "Customer", h.Customer, 3);
        Wb.Field(ws, 4, 8, "Customer eng. approval", null, 3); Wb.Field(ws, 4, 12, "Customer quality approval", null, 2);
        var first = Wb.Grid(ws, 6, [("Part / process no.", 9), ("Process name / operation", 20), ("Machine, device, jig, tool", 16), ("No.", 5), ("Product characteristic", 18), ("Process characteristic", 18),
            ("Special char. class", 8), ("Specification / tolerance", 18), ("Evaluation / measurement technique", 18), ("Sample size", 8), ("Frequency", 10), ("Control method", 18), ("Reaction plan", 26), ("Responsible", 12)], Math.Max(30, (data?.Count ?? 0) + 10), data);
        var n = Math.Max(30, (data?.Count ?? 0) + 10);
        var e = first + n - 1;
        Wb.List(ws.Range(first, 7, e, 7), "", "SC", "CC");
        var s = e + 2;
        ws.Cell(s, 1).Value = "Characteristics"; ws.Cell(s, 2).FormulaA1 = $"COUNTA(E{first}:F{e})";
        ws.Cell(s + 1, 1).Value = "Special (SC/CC)"; ws.Cell(s + 1, 2).FormulaA1 = $"COUNTIF(G{first}:G{e},\"SC\")+COUNTIF(G{first}:G{e},\"CC\")";
        ws.Cell(s + 2, 1).Value = "Missing reaction plan"; ws.Cell(s + 2, 2).FormulaA1 = $"COUNTIFS(E{first}:E{e},\"<>\",M{first}:M{e},\"\")+COUNTIFS(E{first}:E{e},\"\",F{first}:F{e},\"<>\",M{first}:M{e},\"\")";
        ws.Range(s, 1, s + 2, 1).Style.Font.Bold = true; Wb.Calc(ws.Range(s, 2, s + 2, 2));
    }

    static void Msa(XLWorkbook wb, Header h)
    {
        var ws = Wb.Sheet(wb, Tab(8, PlanningRules.Elements[7].Label), "Element 8: Measurement System Analysis (Gauge R&R summary)", 11);
        Block(ws, h, 11);
        ws.Cell(6, 1).Value = "One row per gauge used on a control plan characteristic. %GRR under 10% is acceptable, 10-30% may be acceptable with the customer's agreement, over 30% is not acceptable. ndc should be 5 or more.";
        ws.Range(6, 1, 6, 11).Merge().Style.Font.Italic = true;
        var first = Wb.Grid(ws, 8, [("Gauge ID", 12), ("Gauge type", 16), ("Characteristic", 22), ("Tolerance", 10), ("Study type", 14), ("EV", 8), ("AV", 8), ("PV", 8), ("%GRR (tol.)", 10), ("ndc", 7), ("Result", 14)], 20);
        var last = first + 19;
        Wb.List(ws.Range(first, 5, last, 5), "Crossed GR&R", "Nested GR&R", "Attribute", "Bias / linearity", "Stability");
        for (var r = first; r <= last; r++)
        {
            ws.Cell(r, 9).FormulaA1 = $"IF(OR(D{r}=\"\",F{r}=\"\",G{r}=\"\"),\"\",ROUND(6*SQRT(F{r}^2+G{r}^2)/D{r}*100,1))";
            ws.Cell(r, 10).FormulaA1 = $"IF(OR(F{r}=\"\",G{r}=\"\",H{r}=\"\"),\"\",MAX(1,INT(1.41*H{r}/SQRT(F{r}^2+G{r}^2))))";
            ws.Cell(r, 11).FormulaA1 = $"IF(I{r}=\"\",\"\",IF(I{r}<10,\"Acceptable\",IF(I{r}<=30,\"Conditional\",\"Not acceptable\")))";
        }
        Wb.Calc(ws.Range(first, 9, last, 11));
        var res = ws.Range(first, 11, last, 11);
        res.AddConditionalFormat().WhenEquals("\"Acceptable\"").Fill.SetBackgroundColor(Wb.Good);
        res.AddConditionalFormat().WhenEquals("\"Conditional\"").Fill.SetBackgroundColor(Wb.Warn);
        res.AddConditionalFormat().WhenEquals("\"Not acceptable\"").Fill.SetBackgroundColor(Wb.Bad);
        Wb.Signature(ws, last + 2, 11, "Prepared by", "Approved by");
    }

    static void Dimensional(XLWorkbook wb, Header h)
    {
        var ws = Wb.Sheet(wb, Tab(9, PlanningRules.Elements[8].Label), "Element 9: Dimensional Results", 13);
        Block(ws, h, 13);
        Wb.Field(ws, 5, 1, "Inspection facility", null, 4); Wb.Field(ws, 5, 7, "Samples measured", 5, 2);
        var first = Wb.Grid(ws, 7, [("Balloon", 8), ("Characteristic / spec", 26), ("Nominal", 9), ("- Tol", 7), ("+ Tol", 7), ("Sample 1", 9), ("Sample 2", 9), ("Sample 3", 9), ("Sample 4", 9), ("Sample 5", 9),
            ("Min / max measured", 14), ("OK / NOT OK", 11), ("Gauge", 12)], 40);
        var last = first + 39;
        for (var r = first; r <= last; r++)
        {
            ws.Cell(r, 11).FormulaA1 = $"IF(COUNT(F{r}:J{r})=0,\"\",TEXT(MIN(F{r}:J{r}),\"0.000\")&\" / \"&TEXT(MAX(F{r}:J{r}),\"0.000\"))";
            ws.Cell(r, 12).FormulaA1 = $"IF(OR(C{r}=\"\",COUNT(F{r}:J{r})=0),\"\",IF(AND(MIN(F{r}:J{r})>=C{r}-ABS(D{r}),MAX(F{r}:J{r})<=C{r}+ABS(E{r})),\"OK\",\"NOT OK\"))";
        }
        Wb.Calc(ws.Range(first, 11, last, 12));
        ws.Range(first, 12, last, 12).AddConditionalFormat().WhenEquals("\"OK\"").Fill.SetBackgroundColor(Wb.Good);
        ws.Range(first, 12, last, 12).AddConditionalFormat().WhenEquals("\"NOT OK\"").Fill.SetBackgroundColor(Wb.Bad);
        var s = last + 2;
        ws.Cell(s, 1).Value = "Characteristics";
        ws.Cell(s, 2).FormulaA1 = $"COUNTIF(L{first}:L{last},\"OK\")+COUNTIF(L{first}:L{last},\"NOT OK\")";
        ws.Cell(s + 1, 1).Value = "NOT OK"; ws.Cell(s + 1, 2).FormulaA1 = $"COUNTIF(L{first}:L{last},\"NOT OK\")";
        ws.Cell(s + 2, 1).Value = "Overall"; ws.Cell(s + 2, 2).FormulaA1 = $"IF(B{s}=0,\"\",IF(B{s + 1}=0,\"ALL OK\",\"NOT OK\"))";
        ws.Range(s, 1, s + 2, 1).Style.Font.Bold = true; Wb.Calc(ws.Range(s, 2, s + 2, 2));
        Wb.Signature(ws, s + 4, 13, "Inspected by", "Approved by");
    }

    static void Material(XLWorkbook wb, Header h)
    {
        var ws = Wb.Sheet(wb, Tab(10, PlanningRules.Elements[9].Label), "Element 10: Material and Performance Test Results", 11);
        Block(ws, h, 11);
        Wb.Field(ws, 5, 1, "Test laboratory", null, 4); Wb.Field(ws, 5, 7, "Material spec / grade", null, 3);
        var first = Wb.Grid(ws, 7, [("Test", 22), ("Type", 12), ("Specification", 18), ("Requirement", 18), ("Lower limit", 9), ("Upper limit", 9), ("Result", 9), ("Qty tested", 8),
            ("OK / NOT OK", 11), ("Report no.", 14), ("Date", 11)], 25);
        var last = first + 24;
        Wb.List(ws.Range(first, 2, last, 2), "Material", "Performance", "Durability", "Salt spray", "Hardness", "Chemistry", "Other");
        for (var r = first; r <= last; r++)
            ws.Cell(r, 9).FormulaA1 = $"IF(G{r}=\"\",\"\",IF(AND(OR(E{r}=\"\",G{r}>=E{r}),OR(F{r}=\"\",G{r}<=F{r})),\"OK\",\"NOT OK\"))";
        Wb.Calc(ws.Range(first, 9, last, 9));
        ws.Range(first, 9, last, 9).AddConditionalFormat().WhenEquals("\"OK\"").Fill.SetBackgroundColor(Wb.Good);
        ws.Range(first, 9, last, 9).AddConditionalFormat().WhenEquals("\"NOT OK\"").Fill.SetBackgroundColor(Wb.Bad);
        Wb.Signature(ws, last + 2, 11, "Tested by", "Approved by");
    }

    static void Capability(XLWorkbook wb, Header h)
    {
        var ws = Wb.Sheet(wb, Tab(11, PlanningRules.Elements[10].Label), "Element 11: Initial Process Studies (Ppk)", 12);
        Block(ws, h, 12);
        ws.Cell(6, 1).Value = "Paste the readings for each special characteristic in the data block (one column per characteristic, at least 25 subgroups / 100 readings). Ppk > 1.67 is acceptable, 1.33-1.67 may be acceptable, under 1.33 is not.";
        ws.Range(6, 1, 6, 12).Merge().Style.Font.Italic = true;
        string[] labels = ["Characteristic", "LSL", "USL", "Readings", "Mean", "Std dev", "Pp", "Ppk", "Result"];
        for (var i = 0; i < labels.Length; i++)
        {
            ws.Cell(8 + i, 1).Value = labels[i]; ws.Cell(8 + i, 1).Style.Font.Bold = true; ws.Cell(8 + i, 1).Style.Fill.BackgroundColor = Wb.Head;
        }
        ws.Column(1).Width = 16;
        for (var c = 2; c <= 12; c++)
        {
            var col = XLHelper.GetColumnLetterFromNumber(c);
            ws.Column(c).Width = 12;
            Wb.In(ws.Range(8, c, 10, c));
            var data = $"{col}18:{col}217";
            ws.Cell(11, c).FormulaA1 = $"COUNT({data})";
            ws.Cell(12, c).FormulaA1 = $"IF({col}11<2,\"\",AVERAGE({data}))";
            ws.Cell(13, c).FormulaA1 = $"IF({col}11<2,\"\",STDEV({data}))";
            ws.Cell(14, c).FormulaA1 = $"IF(OR({col}13=\"\",{col}13=0,{col}9=\"\",{col}10=\"\"),\"\",ROUND(({col}10-{col}9)/(6*{col}13),2))";
            ws.Cell(15, c).FormulaA1 = $"IF(OR({col}13=\"\",{col}13=0,{col}9=\"\",{col}10=\"\"),\"\",ROUND(MIN({col}10-{col}12,{col}12-{col}9)/(3*{col}13),2))";
            ws.Cell(16, c).FormulaA1 = $"IF({col}15=\"\",\"\",IF({col}15>1.67,\"Acceptable\",IF({col}15>=1.33,\"Conditional\",\"Not acceptable\")))";
            Wb.Calc(ws.Range(11, c, 16, c));
            ws.Range(12, c, 13, c).Style.NumberFormat.Format = "0.0000";
            Wb.In(ws.Range(18, c, 217, c));
        }
        ws.Cell(17, 1).Value = "Readings below"; ws.Cell(17, 1).Style.Font.Italic = true;
        var res = ws.Range(16, 2, 16, 12);
        res.AddConditionalFormat().WhenEquals("\"Acceptable\"").Fill.SetBackgroundColor(Wb.Good);
        res.AddConditionalFormat().WhenEquals("\"Conditional\"").Fill.SetBackgroundColor(Wb.Warn);
        res.AddConditionalFormat().WhenEquals("\"Not acceptable\"").Fill.SetBackgroundColor(Wb.Bad);
        ws.SheetView.FreezeRows(17);
    }

    static void Aar(XLWorkbook wb, Header h)
    {
        var ws = Wb.Sheet(wb, Tab(13, PlanningRules.Elements[12].Label), "Element 13: Appearance Approval Report", 10, landscape: false);
        Block(ws, h, 10);
        Wb.Field(ws, 5, 1, "Reason for submission", h.Reason, 3); Wb.Field(ws, 5, 6, "Texture / finish spec", null, 4);
        var first = Wb.Grid(ws, 7, [("Color suffix", 10), ("Color name", 16), ("Master no.", 12), ("Master date", 11), ("Material type", 14), ("Material source", 14),
            ("DL", 6), ("Da", 6), ("Db", 6), ("Decision", 12)], 10);
        Wb.List(ws.Range(first, 10, first + 9, 10), "Accepted", "Rejected", "Interim");
        var s = first + 11;
        Wb.Field(ws, s, 1, "Pre-texture evaluation", null, 9);
        Wb.Field(ws, s + 1, 1, "Comments", null, 9); ws.Row(s + 1).Height = 48;
        Wb.Signature(ws, s + 3, 10, "Supplier signature", "Customer signature");
    }

    static void Psw(XLWorkbook wb, Header h)
    {
        var ws = Wb.Sheet(wb, Tab(18, PlanningRules.Elements[17].Label), "Element 18: Part Submission Warrant", 8, landscape: false);
        Wb.Field(ws, 3, 1, "Part name", h.PartName, 3); Wb.Field(ws, 3, 5, "Customer part no.", h.PartNumber, 3);
        Wb.Field(ws, 4, 1, "Engineering drawing / change level", $"{h.Drawing} {h.Revision}".Trim(), 3); Wb.Field(ws, 4, 5, "Dated", null, 3);
        Wb.Field(ws, 5, 1, "Safety / government regulation", null, 3); Wb.List(ws.Range(5, 2, 5, 4), "Yes", "No");
        Wb.Field(ws, 5, 5, "Purchase order no.", null, 3);
        Wb.Field(ws, 6, 1, "Part weight (kg)", null, 3); Wb.Field(ws, 6, 5, "Checking aid no. / rev", null, 3);
        ws.Cell(8, 1).Value = "Organization manufacturing information"; ws.Cell(8, 5).Value = "Customer submittal information";
        ws.Range(8, 1, 8, 8).Style.Font.Bold = true;
        Wb.Field(ws, 9, 1, "Supplier name / code", h.Supplier, 3); Wb.Field(ws, 9, 5, "Customer name / division", h.Customer, 3);
        Wb.Field(ws, 10, 1, "Street address", null, 3); Wb.Field(ws, 10, 5, "Buyer / buyer code", null, 3);
        Wb.Field(ws, 11, 1, "City / state / postal / country", null, 3); Wb.Field(ws, 11, 5, "Application", null, 3);
        Wb.Field(ws, 13, 1, "Materials reporting (IMDS or other)", null, 3); Wb.List(ws.Range(13, 2, 13, 4), "Submitted via IMDS", "Other customer format", "Not required");
        Wb.Field(ws, 13, 5, "Polymeric parts identified (ISO codes)", null, 3); Wb.List(ws.Range(13, 6, 13, 8), "Yes", "No", "N/A");
        Wb.Field(ws, 15, 1, "Reason for submission", h.Reason, 7); Wb.List(ws.Range(15, 2, 15, 8), PlanningRules.Reasons);
        Wb.Field(ws, 16, 1, "Requested submission level", h.Level, 7); Wb.List(ws.Range(16, 2, 16, 8), "1", "2", "3", "4", "5");
        ws.Cell(18, 1).Value = "Submission results"; ws.Cell(18, 1).Style.Font.Bold = true;
        Wb.Field(ws, 19, 1, "Dimensional measurements", null, 3); Wb.Field(ws, 19, 5, "Material and functional tests", null, 3);
        Wb.Field(ws, 20, 1, "Appearance criteria", null, 3); Wb.Field(ws, 20, 5, "Statistical process package", null, 3);
        foreach (var (r, c) in new[] { (19, 2), (19, 6), (20, 2), (20, 6) }) Wb.List(ws.Range(r, c, r, c + 2), "Meet all requirements", "Do not meet all requirements", "N/A");
        Wb.Field(ws, 21, 1, "Elements complete (from index)", null, 7);
        ws.Cell(21, 2).FormulaA1 = "'00 Cover & Index'!C29";
        Wb.Calc(ws.Range(21, 2, 21, 8));
        ws.Cell(23, 1).Value = "Declaration";
        ws.Cell(23, 1).Style.Font.Bold = true;
        ws.Cell(24, 1).Value = "I affirm that the samples represented by this warrant are representative of our parts, which were made by a process that meets all PPAP requirements. I further affirm that these samples were produced at the production rate over the stated hours. Any deviations from this declaration are explained below.";
        ws.Range(24, 1, 24, 8).Merge().Style.Alignment.WrapText = true; ws.Row(24).Height = 48;
        Wb.Field(ws, 25, 1, "Production rate / hours", null, 7);
        Wb.Field(ws, 26, 1, "Explanation / comments", null, 7); ws.Row(26).Height = 48;
        Wb.Field(ws, 28, 1, "Organization authorized signature", null, 3); Wb.Field(ws, 28, 5, "Date", null, 3);
        Wb.Field(ws, 29, 1, "Print name / title", null, 3); Wb.Field(ws, 29, 5, "Phone / e-mail", null, 3);
        ws.Cell(31, 1).Value = "For customer use only"; ws.Cell(31, 1).Style.Font.Bold = true;
        Wb.Field(ws, 32, 1, "PPAP warrant disposition", null, 7); Wb.List(ws.Range(32, 2, 32, 8), "Approved", "Rejected", "Other");
        Wb.Field(ws, 33, 1, "Customer signature / date", null, 7);
        Wb.Field(ws, 34, 1, "Print name / customer tracking no.", null, 7);
    }
}
