namespace Torqd.Api.Planning;

/// <summary>APQP, PPAP, PFMEA and control plan rules, kept apart from the endpoints so they are easy to read and test.</summary>
public static class PlanningRules
{
    // ---- APQP ---------------------------------------------------------------
    public static readonly string[] Phases = ["Plan and define", "Product design", "Process design", "Validation", "Launch and feedback", "Completed"];

    // ---- PPAP ---------------------------------------------------------------
    /// <summary>The 18 PPAP elements (AIAG PPAP 4th edition), key and label.</summary>
    public static readonly (string Key, string Label)[] Elements =
    [
        ("design-records", "Design records"), ("eng-changes", "Engineering change documents"), ("customer-eng-approval", "Customer engineering approval"),
        ("dfmea", "Design FMEA"), ("process-flow", "Process flow diagram"), ("pfmea", "Process FMEA"), ("control-plan", "Control plan"),
        ("msa", "Measurement system analysis"), ("dimensional", "Dimensional results"), ("material-performance", "Material and performance test results"),
        ("initial-studies", "Initial process studies"), ("lab-docs", "Qualified laboratory documentation"), ("aar", "Appearance approval report"),
        ("sample-parts", "Sample production parts"), ("master-sample", "Master sample"), ("checking-aids", "Checking aids"),
        ("csr", "Customer-specific requirements"), ("psw", "Part submission warrant"),
    ];
    public static readonly string[] Reasons = ["New part", "Engineering change", "Tooling change", "Supplier change", "Material change", "Process change", "Location change", "Inactive tooling", "Other"];

    /// <summary>Elements that must be done before a submission at each level. Level 4 is defined by the customer, so only the PSW is enforced.</summary>
    public static IReadOnlyList<string> Required(int level) => level switch
    {
        1 => ["psw"],
        2 => ["psw", "design-records", "eng-changes", "dimensional", "material-performance", "lab-docs"],
        3 or 5 => Elements.Select(e => e.Key).ToList(),
        _ => ["psw"],
    };

    public static readonly Dictionary<string, string[]> PpapMoves = new()
    {
        ["Draft"] = ["Submitted"],
        ["Submitted"] = ["Approved", "Interim approval", "Rejected"],
        ["Interim approval"] = ["Approved", "Rejected", "Draft"],
        ["Rejected"] = ["Draft"],
        ["Approved"] = [],
    };

    public static HashSet<string> Done(string elements) => elements.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet();

    public static string? PpapBlock(PpapSubmission p, string to)
    {
        if (!PpapMoves.TryGetValue(p.Status, out var allowed) || !allowed.Contains(to)) return $"A PPAP that is {p.Status} can't be moved to {to}.";
        if (to == "Submitted")
        {
            var done = Done(p.ElementsDone);
            var missing = Required(p.Level).Where(k => !done.Contains(k)).Select(k => Elements.First(e => e.Key == k).Label).ToList();
            if (missing.Count > 0) return $"Level {p.Level} still needs: {string.Join(", ", missing)}.";
        }
        return null;
    }

    // ---- PFMEA --------------------------------------------------------------

    /// <summary>AIAG-VDA FMEA action priority (simplified table): H, M or L from severity, occurrence and detection.</summary>
    public static string ActionPriority(int s, int o, int d)
    {
        if (s >= 9) return o >= 4 || (o >= 2 && d >= 5) ? "H" : o >= 2 || d >= 7 ? "M" : "L";
        if (s >= 7) return o >= 6 || (o >= 4 && d >= 5) ? "H" : o >= 4 || d >= 7 ? "M" : "L";
        if (s >= 4) return o >= 8 && d >= 5 ? "H" : o >= 6 || (o >= 4 && d >= 7) ? "M" : "L";
        return o >= 8 && d >= 7 ? "M" : "L";
    }

    /// <summary>Checks and fills the worked-out fields on a PFMEA line. Returns why it can't be saved, or null.</summary>
    public static string? Score(PfmeaLine l)
    {
        foreach (var (v, n) in new[] { (l.Severity, "Severity"), (l.Occurrence, "Occurrence"), (l.Detection, "Detection") })
            if (v is < 1 or > 10) return $"{n} must be 1 to 10.";
        if (l.Classification is not ("none" or "SC" or "CC")) return "Classification must be none, SC or CC.";
        l.Rpn = l.Severity * l.Occurrence * l.Detection;
        l.ActionPriority = ActionPriority(l.Severity, l.Occurrence, l.Detection);
        if (l.Severity >= 9) l.Classification = "CC"; // safety / regulatory
        return null;
    }

    public static readonly Dictionary<string, string[]> DocMoves = new()
    {
        ["Draft"] = ["In review"],
        ["In review"] = ["Released", "Draft"],
        ["Released"] = ["Draft", "Obsolete"],
        ["Obsolete"] = [],
    };

    public static string? PfmeaBlock(Pfmea f, IReadOnlyCollection<PfmeaLine> lines, string to)
    {
        if (!DocMoves.TryGetValue(f.Status, out var allowed) || !allowed.Contains(to)) return $"A PFMEA that is {f.Status} can't be moved to {to}.";
        if (to == "Released")
        {
            if (lines.Count == 0) return "Add at least one line first.";
            var open = lines.Where(l => l.ActionPriority == "H" && string.IsNullOrWhiteSpace(l.RecommendedAction)).ToList();
            if (open.Count > 0) return $"{open.Count} high-priority line(s) need a recommended action: {string.Join(", ", open.Take(5).Select(l => l.FailureMode))}.";
        }
        return null;
    }

    // ---- Control plan -------------------------------------------------------

    public static string? ControlPlanBlock(ControlPlan c, IReadOnlyCollection<ControlPlanLine> lines, IReadOnlyCollection<PfmeaLine> pfmeaLines, string to)
    {
        if (!DocMoves.TryGetValue(c.Status, out var allowed) || !allowed.Contains(to)) return $"A control plan that is {c.Status} can't be moved to {to}.";
        if (to == "Released")
        {
            if (lines.Count == 0) return "Add at least one characteristic first.";
            var covered = lines.Where(l => l.PfmeaLineId is not null).Select(l => l.PfmeaLineId!.Value).ToHashSet();
            var gaps = pfmeaLines.Where(p => (p.Classification is "SC" or "CC" || p.ActionPriority == "H") && !covered.Contains(p.Id)).ToList();
            if (gaps.Count > 0) return $"High-risk PFMEA lines aren't covered by the control plan: {string.Join(", ", gaps.Take(5).Select(g => g.FailureMode))}.";
        }
        return null;
    }

    public static string NextRevision(string rev)
    {
        rev = (rev ?? "A").Trim();
        if (int.TryParse(rev, out var n)) return (n + 1).ToString();
        if (rev.Length == 1 && char.IsLetter(rev[0]) && char.ToUpperInvariant(rev[0]) != 'Z') return ((char)(char.ToUpperInvariant(rev[0]) + 1)).ToString();
        return rev + ".1";
    }
}
