using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Services;

namespace Torqd.Api.Planning;

/// <summary>Download each planning record as a working Excel workbook, filled from TORQD. Blank versions are also offered
/// (same layout, nothing filled) so they can be added to the Forms library as templates.</summary>
public static class PlanningWorkbooks
{
    const string Xlsx = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    static PpapWorkbook.Header Blank(string kind) => new($"{kind}-____", "", null, null, null, 3, "New part", null, null, new HashSet<string>(), PlanningRules.Required(3));

    /// <summary>PFMEA lines as grid rows. Order matches the RiskGrid columns: step, requirement, mode, effect, S, class, cause, prevention, O, detection, D, (RPN), (AP), action.</summary>
    static List<object?[]> PfRows(IEnumerable<PfmeaLine> lines) => lines.Select(l => new object?[]
    {
        l.ProcessStep, l.Function, l.FailureMode, l.Effect, l.Severity, l.Classification == "none" ? null : l.Classification, l.Cause, l.PreventionControls,
        l.Occurrence, l.DetectionControls, l.Detection, null, null,
        string.Join(" / ", new[] { l.RecommendedAction, l.Responsible, l.TargetDate?.ToString("MM/dd/yyyy") }.Where(x => !string.IsNullOrWhiteSpace(x))),
    }).ToList();

    static List<object?[]> CpRows(IEnumerable<ControlPlanLine> lines) => lines.Select(l => new object?[]
    {
        l.OperationNo, l.ProcessStep, l.MachineTooling, l.Seq, l.CharacteristicType == "Product" ? l.Characteristic : null, l.CharacteristicType == "Process" ? l.Characteristic : null,
        l.SpecialCharacteristic == "none" ? null : l.SpecialCharacteristic, l.Specification, l.MeasurementMethod, l.SampleSize, l.Frequency, l.ControlMethod, l.ReactionPlan, l.Responsible,
    }).ToList();

    static async Task<(string? Name, string? Drawing)> PartInfo(TorqdDb db, Guid? partId)
    {
        if (partId is not { } id) return (null, null);
        var p = await db.Parts.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        return (p?.Description, p?.DrawingNumber);
    }

    static async Task<string?> CompanyName(TorqdDb db) =>
        await db.Settings.AsNoTracking().Where(s => s.Key == "company.name").Select(s => s.Value).FirstOrDefaultAsync();

    static string Safe(string s) => string.Concat(s.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '-' : c));

    public static void MapPlanningWorkbooks(this WebApplication app)
    {
        // ---- the full 18-element PPAP workbook ----
        app.MapGet("/api/ppap/{id:guid}/workbook", async (Guid id, TorqdDb db, AuditTrail audit) =>
        {
            var p = await db.Set<PpapSubmission>().AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (p is null) return Results.NotFound();
            var bytes = p.Workbook is { Length: > 0 } saved ? saved : await PpapBytes(db, p);
            await audit.RecordAsync("export", "ppap", id.ToString(), $"Downloaded the PPAP workbook for {p.Number}");
            return Results.File(bytes, Xlsx, Safe($"{p.Number} {p.PartNumber} PPAP workbook.xlsx"));
        }).RequireAny(Permissions.PlanningView);

        app.MapGet("/api/planning/templates/{kind}", (string kind) =>
        {
            var bytes = BlankTemplate(kind);
            if (bytes is null) return Results.NotFound();
            var title = kind switch { "ppap" => "PPAP workbook (18 elements)", "apqp" => "APQP project workbook", "pfmea" => "Process FMEA", _ => "Control plan" };
            return Results.File(bytes, Xlsx, $"TORQD {title} - blank.xlsx");
        }).RequireAny(Permissions.PlanningView);

        app.MapGet("/api/pfmea/{id:guid}/workbook", async (Guid id, TorqdDb db) =>
        {
            var f = await db.Set<Pfmea>().AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (f is null) return Results.NotFound();
            var bytes = f.Workbook is { Length: > 0 } saved ? saved : await PfmeaBytes(db, f);
            return Results.File(bytes, Xlsx, Safe($"{f.Number} rev {f.Revision} PFMEA.xlsx"));
        }).RequireAny(Permissions.PlanningView);

        app.MapGet("/api/control-plans/{id:guid}/workbook", async (Guid id, TorqdDb db) =>
        {
            var c = await db.Set<ControlPlan>().AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (c is null) return Results.NotFound();
            var bytes = c.Workbook is { Length: > 0 } saved ? saved : await ControlPlanBytes(db, c);
            return Results.File(bytes, Xlsx, Safe($"{c.Number} rev {c.Revision} Control Plan.xlsx"));
        }).RequireAny(Permissions.PlanningView);

        app.MapGet("/api/apqp/{id:guid}/workbook", async (Guid id, TorqdDb db) =>
        {
            var p = await db.Set<ApqpProject>().AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (p is null) return Results.NotFound();
            var bytes = p.Workbook is { Length: > 0 } saved ? saved : await ApqpBytes(db, p);
            return Results.File(bytes, Xlsx, Safe($"{p.Number} APQP.xlsx"));
        }).RequireAny(Permissions.PlanningView);
    }

    public static byte[]? BlankTemplate(string kind) => kind switch
    {
        "ppap" => PpapWorkbook.Build(Blank("PPAP")),
        "apqp" => ApqpWorkbook(null, [], [], []),
        "pfmea" => PfmeaWorkbook(Blank("PFMEA"), null, []),
        "control-plan" => ControlPlanWorkbook(Blank("CP"), null, null, []),
        _ => null,
    };

    public static async Task<byte[]> PpapBytes(TorqdDb db, PpapSubmission p)
    {
        var (name, drawing) = await PartInfo(db, p.PartId);
        var h = new PpapWorkbook.Header(p.Number, p.PartNumber ?? "", name, p.PartRevision, p.CustomerName, p.Level, p.Reason, await CompanyName(db), drawing,
            PlanningRules.Done(p.ElementsDone), PlanningRules.Required(p.Level));
        return PpapWorkbook.Build(h);
    }

    public static async Task<byte[]> PfmeaBytes(TorqdDb db, Pfmea f)
    {
        var lines = await db.Set<PfmeaLine>().AsNoTracking().Where(l => l.PfmeaId == f.Id).OrderBy(l => l.Seq).ToListAsync();
        var (name, drawing) = await PartInfo(db, f.PartId);
        var h = new PpapWorkbook.Header(f.Number, f.PartNumber ?? "", name, f.Revision, null, 3, "", await CompanyName(db), drawing, new HashSet<string>(), []);
        return PfmeaWorkbook(h, f, lines);
    }

    public static async Task<byte[]> ControlPlanBytes(TorqdDb db, ControlPlan c)
    {
        var lines = await db.Set<ControlPlanLine>().AsNoTracking().Where(l => l.ControlPlanId == c.Id).OrderBy(l => l.Seq).ToListAsync();
        var (name, drawing) = await PartInfo(db, c.PartId);
        var h = new PpapWorkbook.Header(c.Number, c.PartNumber ?? "", name, c.Revision, null, 3, "", await CompanyName(db), drawing, new HashSet<string>(), []);
        return ControlPlanWorkbook(h, c.Phase, c.Number, lines);
    }

    public static async Task<byte[]> ApqpBytes(TorqdDb db, ApqpProject p)
    {
        var ppaps = await db.Set<PpapSubmission>().AsNoTracking().Where(x => x.ApqpProjectId == p.Id || (p.PartId != null && x.PartId == p.PartId)).Select(x => $"{x.Number} (level {x.Level}): {x.Status}").ToListAsync();
        var pf = p.PartId is null ? [] : await db.Set<Pfmea>().AsNoTracking().Where(x => x.PartId == p.PartId).Select(x => $"{x.Number} rev {x.Revision}: {x.Status}").ToListAsync();
        var cps = p.PartId is null ? [] : await db.Set<ControlPlan>().AsNoTracking().Where(x => x.PartId == p.PartId).Select(x => $"{x.Number} {x.Phase} rev {x.Revision}: {x.Status}").ToListAsync();
        return ApqpWorkbook(p, ppaps, pf, cps);
    }

    static byte[] PfmeaWorkbook(PpapWorkbook.Header h, Pfmea? f, List<PfmeaLine> lines)
    {
        using var wb = new XLWorkbook();
        PpapWorkbook.PfmeaSheet(wb, h, PfRows(lines), "PFMEA");
        Scales(wb);
        foreach (var s in wb.Worksheets) Wb.Lock(s);
        return Wb.Bytes(wb);
    }

    static byte[] ControlPlanWorkbook(PpapWorkbook.Header h, string? phase, string? number, List<ControlPlanLine> lines)
    {
        using var wb = new XLWorkbook();
        PpapWorkbook.ControlPlanSheet(wb, h, CpRows(lines), "Control Plan", phase, number);
        foreach (var s in wb.Worksheets) Wb.Lock(s);
        return Wb.Bytes(wb);
    }

    /// <summary>Rating guidance for S, O and D, written for TORQD in plain words (not a copy of the AIAG-VDA tables).</summary>
    static void Scales(XLWorkbook wb)
    {
        var ws = Wb.Sheet(wb, "Rating Scales", "Severity, Occurrence and Detection guidance", 4, landscape: false);
        var rows = new List<object?[]>
        {
            new object?[] { 10, "Safety or regulatory failure without warning", "Failure is almost certain; no prevention in place", "Can't be detected, or not checked" },
            new object?[] { 9, "Safety or regulatory failure with warning", "Very high: new process, no history", "Random audit only" },
            new object?[] { 8, "Part won't work; vehicle can't be used", "High: frequent failures on similar processes", "Visual check by the operator" },
            new object?[] { 7, "Part works but performance is badly reduced", "High: prevention is weak", "Gauging by the operator after the fact" },
            new object?[] { 6, "Part works; comfort or convenience lost", "Moderate: occasional failures", "Gauging at the station, sample based" },
            new object?[] { 5, "Comfort or convenience reduced", "Moderate: prevention partly effective", "Gauging at the station, 100%" },
            new object?[] { 4, "Appearance or noise most customers notice", "Low-moderate: isolated failures", "Variable gauging with SPC" },
            new object?[] { 3, "Appearance or noise many customers notice", "Low: few failures on similar processes", "Automated gauging that stops the line" },
            new object?[] { 2, "Appearance or noise few customers notice", "Very low: proven prevention", "Error-proofing detects the cause" },
            new object?[] { 1, "No noticeable effect", "Failure is prevented by design or error-proofing", "Error-proofing makes the failure impossible" },
        };
        Wb.Grid(ws, 3, [("Rating", 8), ("Severity", 40), ("Occurrence", 40), ("Detection", 40)], 10, rows);
        ws.Cell(15, 1).Value = "Use your customer's own tables if they require them. Action priority (H/M/L) on the PFMEA sheet follows the AIAG-VDA logic of severity first, then occurrence, then detection.";
        ws.Range(15, 1, 15, 4).Merge().Style.Alignment.WrapText = true; ws.Row(15).Height = 36;
    }

    static byte[] ApqpWorkbook(ApqpProject? p, List<string> ppaps, List<string> pfmeas, List<string> plans)
    {
        using var wb = new XLWorkbook();
        var ws = Wb.Sheet(wb, "APQP Timing & Gates", "APQP Project: Timing Plan and Phase Gates", 10);
        Wb.Field(ws, 2, 1, "Project no.", p?.Number, 2); Wb.Field(ws, 2, 4, "Title", p?.Title, 3); Wb.Field(ws, 2, 8, "Current phase", p?.Phase, 2);
        Wb.Field(ws, 3, 1, "Part number", p?.PartNumber, 2); Wb.Field(ws, 3, 4, "Customer", p?.CustomerName, 3); Wb.Field(ws, 3, 8, "Target launch", p?.TargetLaunch, 2);
        Wb.Field(ws, 4, 1, "Project lead", p?.LeadName, 2); Wb.Field(ws, 4, 4, "Scope", p?.Scope, 6);
        var tasks = new (string Phase, string Task)[]
        {
            ("1 Plan and define", "Voice of the customer / customer requirements"), ("1 Plan and define", "Customer-specific requirements reviewed"),
            ("1 Plan and define", "Feasibility commitment signed"), ("1 Plan and define", "Preliminary bill of materials"), ("1 Plan and define", "Preliminary process flow"),
            ("1 Plan and define", "Preliminary special characteristics list"), ("1 Plan and define", "Design and reliability goals"),
            ("2 Product design", "Design FMEA"), ("2 Product design", "Design verification plan and report (DVP&R)"), ("2 Product design", "Drawings and specifications released"),
            ("2 Product design", "Prototype control plan"), ("2 Product design", "Prototype build and test"), ("2 Product design", "New equipment, tooling and gauge requirements"),
            ("3 Process design", "Packaging standards"), ("3 Process design", "Process flow diagram"), ("3 Process design", "Floor plan layout"),
            ("3 Process design", "Process FMEA released"), ("3 Process design", "Pre-launch control plan released"), ("3 Process design", "Work instructions"),
            ("3 Process design", "MSA plan"), ("3 Process design", "Preliminary capability study plan"),
            ("4 Validation", "Significant production run"), ("4 Validation", "Measurement system evaluation"), ("4 Validation", "Preliminary process capability (Ppk)"),
            ("4 Validation", "Production validation testing"), ("4 Validation", "Packaging evaluation"), ("4 Validation", "Production control plan released"),
            ("4 Validation", "PPAP submitted and approved"), ("4 Validation", "Quality planning sign-off"),
            ("5 Launch and feedback", "Reduced variation"), ("5 Launch and feedback", "Customer satisfaction / field feedback"),
            ("5 Launch and feedback", "Delivery and service"), ("5 Launch and feedback", "Lessons learned recorded"),
        };
        var first = Wb.Grid(ws, 6, [("Phase", 18), ("Deliverable", 40), ("Owner", 16), ("Planned start", 12), ("Planned finish", 12), ("Actual finish", 12),
            ("Status", 12), ("Days late", 9), ("Evidence / link", 24), ("Notes", 24)], tasks.Length + 5,
            tasks.Select(t => new object?[] { t.Phase, t.Task }).ToList());
        var last = first + tasks.Length + 4;
        Wb.List(ws.Range(first, 7, last, 7), "Not started", "In progress", "Done", "At risk", "N/A");
        for (var r = first; r <= last; r++)
        {
            ws.Cell(r, 8).FormulaA1 = $"IF(E{r}=\"\",\"\",IF(F{r}<>\"\",MAX(0,F{r}-E{r}),IF(TODAY()>E{r},TODAY()-E{r},0)))";
            foreach (var c in new[] { 4, 5, 6 }) ws.Cell(r, c).Style.DateFormat.Format = "mm/dd/yyyy";
        }
        Wb.Calc(ws.Range(first, 8, last, 8));
        var st = ws.Range(first, 7, last, 7);
        st.AddConditionalFormat().WhenEquals("\"Done\"").Fill.SetBackgroundColor(Wb.Good);
        st.AddConditionalFormat().WhenEquals("\"At risk\"").Fill.SetBackgroundColor(Wb.Bad);
        st.AddConditionalFormat().WhenEquals("\"In progress\"").Fill.SetBackgroundColor(Wb.Warn);
        ws.Range(first, 8, last, 8).AddConditionalFormat().WhenGreaterThan(0).Fill.SetBackgroundColor(Wb.Bad);
        var s = last + 2;
        ws.Cell(s, 1).Value = "Done"; ws.Cell(s, 2).FormulaA1 = $"COUNTIF(G{first}:G{last},\"Done\")&\" of \"&(COUNTA(B{first}:B{last})-COUNTIF(G{first}:G{last},\"N/A\"))";
        ws.Cell(s + 1, 1).Value = "Late items"; ws.Cell(s + 1, 2).FormulaA1 = $"COUNTIF(H{first}:H{last},\">0\")";
        ws.Range(s, 1, s + 1, 1).Style.Font.Bold = true; Wb.Calc(ws.Range(s, 2, s + 1, 2));

        var g = Wb.Sheet(wb, "Gate Reviews", "Phase Gate Reviews", 8, landscape: false);
        var gates = new[] { "Gate 1: Plan and define", "Gate 2: Product design", "Gate 3: Process design", "Gate 4: Validation (PPAP)", "Gate 5: Launch and feedback" };
        var gf = Wb.Grid(g, 3, [("Gate", 28), ("Review date", 12), ("Decision", 14), ("Open items", 30), ("Approved by", 18), ("Notes", 30)], 5, gates.Select(x => new object?[] { x }).ToList());
        Wb.List(g.Range(gf, 3, gf + 4, 3), "Go", "Go with actions", "No go");
        g.Range(gf, 3, gf + 4, 3).AddConditionalFormat().WhenEquals("\"Go\"").Fill.SetBackgroundColor(Wb.Good);
        g.Range(gf, 3, gf + 4, 3).AddConditionalFormat().WhenEquals("\"No go\"").Fill.SetBackgroundColor(Wb.Bad);
        g.Cell(gf + 6, 1).Value = "Linked in TORQD (at download)"; g.Cell(gf + 6, 1).Style.Font.Bold = true;
        var row = gf + 7;
        foreach (var (label, items) in new[] { ("PPAP", ppaps), ("PFMEA", pfmeas), ("Control plans", plans) })
        {
            g.Cell(row, 1).Value = label;
            g.Cell(row, 2).Value = items.Count == 0 ? "None yet" : string.Join("; ", items);
            g.Range(row, 2, row, 6).Merge().Style.Alignment.WrapText = true;
            row++;
        }

        var f = Wb.Sheet(wb, "Feasibility", "Team Feasibility Commitment", 6, landscape: false);
        var qs = new[]
        {
            "Is the product adequately defined (requirements, specifications) to evaluate feasibility?", "Can engineering performance specifications be met as written?",
            "Can the product be made to the tolerances on the drawing?", "Can the product be made with capability that meets requirements?",
            "Is there adequate capacity to make the product?", "Does the design allow efficient material handling?",
            "Can the product be made without unusual capital, tooling or equipment cost?", "Can the product be made without unusual alternative methods?",
            "Is statistical process control required on the product?", "Is SPC presently used on similar products, and are those processes in control and capable?",
            "Are customer-specific requirements understood and achievable?", "Are packaging and labeling requirements understood?",
        };
        var ff = Wb.Grid(f, 3, [("#", 5), ("Consideration", 60), ("Yes / No", 10), ("Comment", 40)], qs.Length, qs.Select((q, i) => new object?[] { i + 1, q }).ToList());
        Wb.List(f.Range(ff, 3, ff + qs.Length - 1, 3), "Yes", "No");
        var conc = ff + qs.Length + 1;
        f.Cell(conc, 2).Value = "Conclusion"; f.Cell(conc, 3).FormulaA1 = $"IF(COUNTIF(C{ff}:C{ff + qs.Length - 1},\"No\")>0,\"Feasible with changes\",IF(COUNTIF(C{ff}:C{ff + qs.Length - 1},\"Yes\")={qs.Length},\"Feasible\",\"\"))";
        f.Range(conc, 3, conc, 4).Merge(); Wb.Calc(f.Range(conc, 3, conc, 4)); f.Cell(conc, 2).Style.Font.Bold = true;
        Wb.Signature(f, conc + 2, 6, "Team member", "Team member", "Team member");
        foreach (var s2 in wb.Worksheets) Wb.Lock(s2);
        return Wb.Bytes(wb);
    }
}
