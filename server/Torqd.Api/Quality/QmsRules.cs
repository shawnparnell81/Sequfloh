namespace Torqd.Api.Quality;

/// <summary>The quality rules, kept apart from the endpoints so they are easy to read and test.</summary>
public static class QmsRules
{
    public static readonly string[] CapaKinds = ["Corrective", "Preventive"];
    public static readonly string[] CapaSources = ["NCR", "Complaint", "Audit", "SCAR", "Management review", "SPC", "Risk", "Other"];
    public static readonly string[] Severities = ["Minor", "Major", "Critical"];
    public static readonly string[] RootCauseMethods = ["5 Why", "Ishikawa", "Is / Is not", "Fault tree", "Other"];
    public static readonly string[] ActionKinds = ["Containment", "Corrective", "Preventive"];
    public static readonly string[] ComplaintCategories = ["Warranty claim", "Field failure", "Fitment", "Noise / vibration", "Cosmetic", "Performance", "Packaging / labeling", "Documentation", "Safety"];
    public static readonly string[] SupplierTypes = ["Material", "Component", "Outside process", "Calibration lab", "Test lab", "Other"];
    public static readonly string[] Certifications = ["IATF 16949", "ISO 9001", "ISO/IEC 17025", "None"];
    public static readonly string[] Risks = ["Low", "Medium", "High"];
    public static readonly string[] Dispositions = ["Use as is", "Rework", "Repair", "Scrap", "Return to supplier", "Regrade"];

    // ---- CAPA --------------------------------------------------------------

    /// <summary>Status moves a CAPA may make. Closing and reopening need capa.close.</summary>
    public static readonly Dictionary<string, string[]> CapaMoves = new()
    {
        ["Open"] = ["In progress", "Cancelled"],
        ["In progress"] = ["Verifying", "Cancelled"],
        ["Verifying"] = ["Closed", "In progress"],
        ["Closed"] = ["In progress"],
        ["Cancelled"] = ["Open"],
    };

    /// <summary>Why a CAPA can't move to <paramref name="to"/>, or null when it can.</summary>
    public static string? CapaBlock(CapaRecord c, IReadOnlyCollection<CapaAction> actions, string to)
    {
        if (!CapaMoves.TryGetValue(c.Status, out var allowed) || !allowed.Contains(to))
            return $"A CAPA that is {c.Status} can't be moved to {to}.";
        if (to == "Verifying")
        {
            if (string.IsNullOrWhiteSpace(c.RootCause)) return "Record the root cause (D4) first.";
            if (actions.Count == 0) return "Add at least one action first.";
            if (actions.Any(a => a.Status == "Open")) return "Finish every action first.";
        }
        if (to == "Closed")
        {
            if (string.IsNullOrWhiteSpace(c.RootCause)) return "Record the root cause (D4) first.";
            if (string.IsNullOrWhiteSpace(c.Verification)) return "Record how the actions were proven effective (D6) first.";
            if (actions.Any(a => a.Status != "Verified")) return "Verify every action first.";
        }
        return null;
    }

    // ---- Complaints --------------------------------------------------------

    /// <summary>Days to respond by severity, from the date received.</summary>
    public static int ResponseDays(string severity) => severity switch { "Critical" => 1, "Major" => 5, _ => 10 };

    /// <summary>A safety complaint is always critical and always safety related.</summary>
    public static void NormalizeComplaint(ComplaintRecord c)
    {
        if (c.Category == "Safety") c.SafetyRelated = true;
        if (c.SafetyRelated) c.Severity = "Critical";
        c.ResponseDue ??= c.ReceivedOn.AddDays(ResponseDays(c.Severity));
    }

    public static readonly Dictionary<string, string[]> ComplaintMoves = new()
    {
        ["Received"] = ["Investigating", "Rejected"],
        ["Investigating"] = ["Responded", "Rejected"],
        ["Responded"] = ["Closed", "Investigating"],
        ["Closed"] = ["Investigating"],
        ["Rejected"] = ["Received"],
    };

    public static string? ComplaintBlock(ComplaintRecord c, string to, CapaRecord? capa)
    {
        if (!ComplaintMoves.TryGetValue(c.Status, out var allowed) || !allowed.Contains(to))
            return $"A complaint that is {c.Status} can't be moved to {to}.";
        if (to == "Responded" && string.IsNullOrWhiteSpace(c.Response)) return "Write the response to the customer first.";
        if (to == "Closed")
        {
            if (string.IsNullOrWhiteSpace(c.RootCause)) return "Record the root cause first.";
            if ((c.Severity is "Major" or "Critical" || c.SafetyRelated) && capa is null)
                return "A major, critical or safety complaint needs a linked CAPA before it closes.";
        }
        return null;
    }

    // ---- Suppliers ---------------------------------------------------------

    /// <summary>Quality 50%, delivery 30%, responsiveness 20%, less 5 points per SCAR. Ratings: A 90+, B 75+, C 60+, D below.</summary>
    public static (decimal Score, string Rating) Score(decimal ppm, decimal onTimePercent, int responsiveness, int scars)
    {
        var quality = Math.Max(0m, 100m - ppm / 10m);
        var score = 0.5m * quality + 0.3m * onTimePercent + 2m * responsiveness - 5m * scars;
        score = Math.Round(Math.Clamp(score, 0m, 100m), 1);
        var rating = score >= 90 ? "A" : score >= 75 ? "B" : score >= 60 ? "C" : "D";
        return (score, rating);
    }

    public static readonly Dictionary<string, string[]> SupplierMoves = new()
    {
        ["Prospective"] = ["Approved", "Conditional", "Disqualified"],
        ["Approved"] = ["Conditional", "Disqualified"],
        ["Conditional"] = ["Approved", "Disqualified"],
        ["Disqualified"] = ["Prospective"],
    };

    public static string? SupplierBlock(Supplier s, string to, string? reason)
    {
        if (!SupplierMoves.TryGetValue(s.Status, out var allowed) || !allowed.Contains(to))
            return $"A supplier that is {s.Status} can't be moved to {to}.";
        if (to is "Conditional" or "Disqualified" && string.IsNullOrWhiteSpace(reason)) return "Type the reason.";
        if (to == "Approved")
        {
            if (s.SupplierType is "Calibration lab" or "Test lab" && s.Certification != "ISO/IEC 17025")
                return "A calibration or test lab must hold ISO/IEC 17025 accreditation.";
            if (s.Risk == "High" && s.Certification == "None")
                return "A high-risk supplier with no certification can only be approved conditionally.";
        }
        return null;
    }

    // ---- SCAR --------------------------------------------------------------

    public static readonly string[] ScarStages = ["Issued", "Containment", "Root cause", "Corrective action", "Verification", "Closed"];

    public static string? ScarBlock(ScarRecord s, string to)
    {
        if (to == "Escalated") return s.Status is "Closed" or "Escalated" ? $"A SCAR that is {s.Status} can't be escalated." : null;
        if (s.Status == "Escalated") return to == "Containment" ? null : "Resume an escalated SCAR at Containment.";
        var from = Array.IndexOf(ScarStages, s.Status);
        var next = Array.IndexOf(ScarStages, to);
        if (from < 0 || next != from + 1) return $"A SCAR at {s.Status} moves next to {(from >= 0 && from + 1 < ScarStages.Length ? ScarStages[from + 1] : "nothing")}.";
        string? need = to switch
        {
            "Root cause" when string.IsNullOrWhiteSpace(s.Containment) => "the supplier's containment",
            "Corrective action" when string.IsNullOrWhiteSpace(s.RootCause) => "the supplier's root cause",
            "Verification" when string.IsNullOrWhiteSpace(s.CorrectiveAction) => "the supplier's corrective action",
            "Closed" when string.IsNullOrWhiteSpace(s.Verification) => "how the fix was verified",
            _ => null,
        };
        return need is null ? null : $"Record {need} first.";
    }

    // ---- MRB ---------------------------------------------------------------

    /// <summary>Use as is and repair change the part from the drawing, so the customer must approve them.</summary>
    public static bool NeedsCustomerApproval(string disposition) => disposition is "Use as is" or "Repair";

    /// <summary>Why an NCR can't close yet because of its MRB dispositions, or null.</summary>
    public static string? MrbCloseBlock(int? quantityAffected, IReadOnlyCollection<MrbDisposition> dispositions)
    {
        if (dispositions.Any(d => d.CustomerApprovalRequired && string.IsNullOrWhiteSpace(d.CustomerApprovalReference)))
            return "An MRB disposition is waiting for the customer's approval reference.";
        var qty = quantityAffected ?? 0;
        if (dispositions.Count > 0 && dispositions.Sum(d => d.Quantity) < qty)
            return $"Only {dispositions.Sum(d => d.Quantity)} of {qty} pieces have an MRB disposition.";
        return null;
    }

    // ---- Numbers -----------------------------------------------------------

    public static string NextNumber(string prefix, int year, IEnumerable<string> takenKeys)
    {
        var head = $"{prefix}-{year}-";
        var max = 0;
        foreach (var key in takenKeys)
            if (key.StartsWith(head, StringComparison.OrdinalIgnoreCase) && int.TryParse(key[head.Length..], out var n) && n > max) max = n;
        return head + (max + 1).ToString("0000");
    }

    public static int LocalYear()
    {
        TimeZoneInfo zone;
        try { zone = TimeZoneInfo.FindSystemTimeZoneById("America/New_York"); } catch { zone = TimeZoneInfo.Utc; }
        return TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, zone).Year;
    }

    public static string? Pick(string? value, string[] allowed, string label)
        => value is null || allowed.Contains(value) ? null : $"{label} must be one of: {string.Join(", ", allowed)}.";

    public static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
