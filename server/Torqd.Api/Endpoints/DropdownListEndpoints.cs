using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Services;

namespace Torqd.Api.Endpoints;

/// <summary>An editable dropdown list. Built-in lists come from Sequfloh's reference lists; Admins add their own custom lists.</summary>
public class DropdownList
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Key { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public bool BuiltIn { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public List<DropdownValue> Values { get; set; } = new();
}

public class DropdownValue
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ListId { get; set; }
    public string Label { get; set; } = "";
    public int Seq { get; set; }
    public bool IsActive { get; set; } = true;
    public bool IsDefault { get; set; }
}

public record DropdownValueSave(Guid? Id, string Label, bool IsActive, bool IsDefault);
public record DropdownListSave(string Name, string? Description, List<DropdownValueSave>? Values);

public static partial class DropdownListEndpoints
{
    public record Seed(string Key, string Name, string Description, string[] Values);

    /// <summary>
    /// Sequfloh's own reference lists with the values Sequfloh seeded, word for word. Lists TORQ'D already keeps elsewhere are left out:
    /// product families (Product lines), customers, brands and priorities (Admin · Work order types).
    /// </summary>
    public static readonly Seed[] Seeds =
    [
        new("work-instruction-types", "Work instruction types", "Instruction types offered when a work instruction is created.", ["Validation", "Validation / FAI", "FAI", "Repair Work Instruction", "Inspection", "Procedure Instructions"]),
        new("document-types", "Document types", "Kinds of referenced documents (drawings, specifications, procedures).", ["Drawing", "Specification", "Procedure", "Test standard", "Protocol", "Engineering document", "Change record"]),
        new("validation-types", "Validation types", "Kinds of validation.", ["Design validation", "Process validation", "Equipment qualification", "Software validation", "Test method validation", "Packaging validation", "Material validation"]),
        new("validation-results", "Validation results", "Results of a validation.", ["Pending", "Pass", "Fail", "Conditional"]),
        new("fai-types", "FAI types", "Kinds of first article inspection.", ["Full FAI", "Partial FAI", "Delta FAI"]),
        new("inspection-results", "Inspection results", "Results of an FAI inspection.", ["Pending", "Accepted", "Rejected", "Conditionally accepted"]),
        new("characteristic-results", "Characteristic results", "Results of one FAI characteristic.", ["Pass", "Fail", "Not applicable"]),
        new("repair-types", "Repair types", "Kinds of repair.", ["Field return repair", "In-process repair", "Warranty repair", "Customer-paid repair", "Refurbishment"]),
        new("repair-categories", "Repair categories", "Repair categories.", ["Electrical", "Mechanical", "Cosmetic", "Hydraulic / pneumatic", "Software / firmware", "Structural"]),
        new("repair-descriptions", "Repair descriptions", "Controlled repair descriptions used by Repair Work Instructions.",
            ["Inspection and diagnosis", "Disassembly", "Cleaning", "Component replacement", "Adjustment", "Rework", "Electrical repair", "Mechanical repair", "Cosmetic repair", "Leak correction",
             "Connector repair", "Fastener replacement", "Functional restoration", "Final testing", "Other controlled repair"]),
        new("repair-test-results", "Test results", "Results of a test on a repair work order.", ["Pass", "Fail", "Retest required"]),
        new("repair-failure-reasons", "Repair failure reasons", "Why a repair or repair test failed.", ["Fault not found", "Repair ineffective", "Additional damage found", "Part not available", "Test equipment fault", "Workmanship"]),
        new("inspection-sub-types", "Inspection sub-types", "Kinds of inspection and warranty work orders.", ["AQL", "Supplier request", "Warranty claim", "Product alert", "Non-conformance"]),
        new("discovery-methods", "Discovery methods", "How a supplier nonconformance was found, on the work order findings and chargeback report.",
            ["AQL sampling inspection", "Warranty claim inspection", "Product alert", "Recall", "Incoming inspection", "In-process", "Customer complaint", "Other"]),
        new("inspection-reasons", "Inspection request reasons", "Why an inspection is requested.", ["Supplier request", "Warranty claim", "AQL sample result", "Random inspection", "Customer request", "Defect driven"]),
        new("cancellation-reasons", "Cancellation reasons", "Why a task is canceled.", ["Order canceled", "Duplicate task", "Created in error", "Superseded by another task", "Other"]),
        new("units-of-measure", "Units of measure", "Units used in steps, characteristics and parts lists.", ["EA", "mm", "in", "N·m", "lbf·in", "V", "A", "Ω", "°C", "%RH", "kPa", "psi", "s", "min", "g", "kg"]),
        new("qualification-labels", "Qualification labels", "Qualifications required for steps and technicians.", ["Trained operator", "Certified technician", "Senior technician", "Qualified inspector", "ESD trained", "Soldering certified"]),
        new("operation-categories", "Operation categories", "Categories of reusable operation steps.", ["Inspection", "Disassembly", "Assembly", "Cleaning", "Test", "Adjustment", "Packaging", "Labeling", "Safety"]),
        new("equipment-types", "Equipment types", "Equipment types used in instructions.", ["Hand tool", "Torque tool", "Gauge", "Test equipment", "Fixture", "Software", "Environmental monitor"]),
        new("evidence-types", "Evidence types", "Kinds of evidence references.", ["Photo", "Measurement record", "Test report", "Certificate", "Data file"]),
        new("indirect-tasks", "Indirect tasks", "Tasks a person clocks onto when they are not on a work order.",
            ["Lab Setup", "Training", "Lab Cleaning", "Admin Work (paperwork, writing processes / work instructions)", "Meetings", "Equipment Maintenance / Calibration", "Waiting on Parts / Material"]),
        new("inspection-types", "Inspection types", "Kinds of inspection request. Add more here. AQL sampling is the sampling inspection; it does not use an AQL table.",
            ["Incoming", "AQL sampling", "Customer complaint", "Supplier request"]),
        new("ncr-decisions", "NCR decisions", "Choices when a part is not repaired. Nothing is chosen until someone with the decision permission picks one.",
            ["Repair", "Rework", "Use as is with concession", "Scrap", "Re-inspect or re-test", "Other"]),
    ];

    /// <summary>Adds any built-in list that isn't there yet. A list that exists is never touched, so Admin edits stay.</summary>
    public static async Task SeedAsync(TorqdDb db)
    {
        var have = await db.DropdownLists.Select(l => l.Key).ToListAsync();
        foreach (var s in Seeds.Where(s => !have.Contains(s.Key)))
            db.DropdownLists.Add(new DropdownList { Key = s.Key, Name = s.Name, Description = s.Description, BuiltIn = true, Values = s.Values.Select((v, i) => new DropdownValue { Label = v, Seq = i + 1 }).ToList() });
        await db.SaveChangesAsync();
    }

    [GeneratedRegex("[^a-z0-9]+")] private static partial Regex NotSlug();

    static object View(DropdownList l) => new
    {
        l.Id, l.Key, l.Name, l.Description, l.BuiltIn,
        values = l.Values.OrderBy(v => v.Seq).Select(v => new { v.Id, v.Label, v.IsActive, v.IsDefault }),
    };

    static string? Problem(DropdownListSave req)
    {
        if (string.IsNullOrWhiteSpace(req.Name)) return "Give the list a name.";
        if (req.Name.Trim().Length > 120) return "Keep the name to 120 characters.";
        if (req.Description?.Length > 500) return "Keep the description to 500 characters.";
        var labels = (req.Values ?? []).Select(v => v.Label?.Trim() ?? "").ToList();
        if (labels.Any(string.IsNullOrEmpty)) return "Every value needs a label.";
        if (labels.Any(x => x.Length > 200)) return "Keep each value to 200 characters.";
        if (labels.GroupBy(x => x, StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1)) return "Each value can be in the list once.";
        if ((req.Values ?? []).Count(v => v.IsDefault) > 1) return "Pick one default at most.";
        return null;
    }

    public static void MapDropdownLists(this WebApplication app)
    {
        // Active values of every list, for dropdowns on screens.
        app.MapGet("/api/dropdowns", async (TorqdDb db) =>
            (await db.DropdownLists.AsNoTracking().Include(l => l.Values).OrderBy(l => l.Name).ToListAsync())
                .ToDictionary(l => l.Key, l => l.Values.Where(v => v.IsActive).OrderBy(v => v.Seq).Select(v => new { v.Label, v.IsDefault }))).RequireAny();

        app.MapGet("/api/admin/dropdowns", async (TorqdDb db) =>
            (await db.DropdownLists.AsNoTracking().Include(l => l.Values).OrderByDescending(l => l.BuiltIn).ThenBy(l => l.Name).ToListAsync()).Select(View)).RequireAny(Permissions.SettingsManage);

        app.MapPost("/api/admin/dropdowns", async (DropdownListSave req, TorqdDb db, AuditTrail audit) =>
        {
            if (Problem(req) is { } bad) return Validate.Problem(bad);
            var name = req.Name.Trim();
            if (await db.DropdownLists.AnyAsync(l => l.Name.ToLower() == name.ToLower())) return Validate.Problem("There's already a list with that name.", 409);
            var slug = "custom-" + NotSlug().Replace(name.ToLowerInvariant(), "-").Trim('-');
            var key = slug; var n = 2;
            while (await db.DropdownLists.AnyAsync(l => l.Key == key)) key = $"{slug}-{n++}";
            var l = new DropdownList { Key = key, Name = name, Description = req.Description?.Trim() is { Length: > 0 } d ? d : null,
                Values = (req.Values ?? []).Select((v, i) => new DropdownValue { Label = v.Label.Trim(), Seq = i + 1, IsActive = v.IsActive, IsDefault = v.IsDefault }).ToList() };
            db.DropdownLists.Add(l);
            await db.SaveChangesAsync();
            await audit.RecordAsync("dropdown", l.Id.ToString(), l.Key, $"Added dropdown list {l.Name}");
            return Results.Ok(View(l));
        }).RequireAny(Permissions.SettingsManage);

        app.MapPut("/api/admin/dropdowns/{id:guid}", async (Guid id, DropdownListSave req, TorqdDb db, AuditTrail audit) =>
        {
            var l = await db.DropdownLists.Include(x => x.Values).FirstOrDefaultAsync(x => x.Id == id);
            if (l is null) return Results.NotFound();
            if (Problem(req) is { } bad) return Validate.Problem(bad);
            var name = req.Name.Trim();
            if (await db.DropdownLists.AnyAsync(x => x.Id != id && x.Name.ToLower() == name.ToLower())) return Validate.Problem("There's already a list with that name.", 409);
            l.Name = name; l.Description = req.Description?.Trim() is { Length: > 0 } d ? d : null;
            var incoming = req.Values ?? [];
            var keep = incoming.Where(v => v.Id is not null).Select(v => v.Id!.Value).ToHashSet();
            db.DropdownValues.RemoveRange(l.Values.Where(v => !keep.Contains(v.Id)));
            for (var i = 0; i < incoming.Count; i++)
            {
                var v = incoming[i];
                var row = v.Id is { } vid ? l.Values.FirstOrDefault(x => x.Id == vid) : null;
                if (row is null) { row = new DropdownValue { ListId = l.Id }; db.DropdownValues.Add(row); }
                row.Label = v.Label.Trim(); row.Seq = i + 1; row.IsActive = v.IsActive; row.IsDefault = v.IsDefault;
            }
            await db.SaveChangesAsync();
            await audit.RecordAsync("dropdown", l.Id.ToString(), l.Key, $"Changed dropdown list {l.Name}");
            var fresh = await db.DropdownLists.AsNoTracking().Include(x => x.Values).FirstAsync(x => x.Id == id);
            return Results.Ok(View(fresh));
        }).RequireAny(Permissions.SettingsManage);

        app.MapDelete("/api/admin/dropdowns/{id:guid}", async (Guid id, TorqdDb db, AuditTrail audit) =>
        {
            var l = await db.DropdownLists.FirstOrDefaultAsync(x => x.Id == id);
            if (l is null) return Results.NotFound();
            if (l.BuiltIn) return Validate.Problem("Built-in lists can't be deleted. Turn values off instead.", 409);
            db.DropdownLists.Remove(l);
            await db.SaveChangesAsync();
            await audit.RecordAsync("dropdown", l.Id.ToString(), l.Key, $"Deleted dropdown list {l.Name}");
            return Results.NoContent();
        }).RequireAny(Permissions.SettingsManage);
    }
}
