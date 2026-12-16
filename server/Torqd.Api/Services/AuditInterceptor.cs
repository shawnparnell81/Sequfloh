using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Torqd.Api.Data;
using Torqd.Api.Domain;

namespace Torqd.Api.Services;

public record AuditChange(string F, string? O, string? N);

/// <summary>
/// Writes the change history for every save, whatever screen or endpoint made it: who, when, which record, and each
/// field's old and new value. The history lines are added to the same save, so a change and its history are stored
/// together or not at all. Existing history can never be edited or deleted. This is also the single place a future
/// "locked record" rule can refuse a save.
/// </summary>
public sealed class AuditInterceptor(IServiceProvider sp) : SaveChangesInterceptor
{
    // Records the history never lists: its own table, key storage, chat traffic and logs that are history themselves.
    private static readonly HashSet<Type> Skip =
    [
        typeof(AuditEntry), typeof(FileVersion), typeof(ReportRun), typeof(Sync.XDriveItem), typeof(Sync.XDriveRun),
        typeof(Forms.Built.FormEntryEvent),
        typeof(Message), typeof(MessageAttachment), typeof(MessageReaction), typeof(Conversation), typeof(ConversationMember),
        typeof(Erp.NetSuiteProfile),
        typeof(Microsoft.AspNetCore.DataProtection.EntityFrameworkCore.DataProtectionKey),
    ];

    private static readonly Dictionary<Type, string> TypeNames = new()
    {
        [typeof(WorkOrder)] = "work-order", [typeof(WorkOrderType)] = "wo-type", [typeof(FaiPart)] = "fai-part", [typeof(Part)] = "part", [typeof(Drawing)] = "drawing",
        [typeof(Project)] = "project", [typeof(ChargebackReport)] = "chargeback", [typeof(FormTemplate)] = "form", [typeof(FilledForm)] = "filled-form",
        [typeof(StoredFile)] = "file", [typeof(Folder)] = "folder", [typeof(DrawingFolder)] = "drawing-folder", [typeof(ProductLine)] = "product-line",
        [typeof(Work.InspectionRequest)] = "inspection", [typeof(SavedReport)] = "report", [typeof(TimeEntry)] = "time", [typeof(UserInvite)] = "invite",
        [typeof(Work.Site)] = "site", [typeof(Work.NcrRecord)] = "ncr", [typeof(Work.RepairProfile)] = "repair-profile",
        [typeof(Work.DevelopmentPacket)] = "development",
        [typeof(ShareLink)] = "share", [typeof(AppSetting)] = "setting", [typeof(WorkInstruction)] = "work-instruction",
        [typeof(WorkInstructionFolder)] = "work-instruction-folder",
        [typeof(Forms.Built.FormDesign)] = "form-design", [typeof(Forms.Built.FormEntry)] = "form-entry",
    };

    // Child record -> the record whose page should also show its changes: (parent type, property holding the parent's id).
    private static readonly Dictionary<Type, (string Type, string Prop)> Parents = new()
    {
        [typeof(WorkOrderCrew)] = ("work-order", "WorkOrderId"), [typeof(WorkOrderPart)] = ("work-order", "WorkOrderId"),
        [typeof(WorkOrderTestFile)] = ("work-order", "WorkOrderId"), [typeof(WorkOrderDrawingLink)] = ("work-order", "WorkOrderId"),
        [typeof(TimeEntry)] = ("work-order", "WorkOrderId"), [typeof(ProjectCost)] = ("project", "ProjectId"),
        [typeof(ChargebackLink)] = ("chargeback", "ReportId"), [typeof(ChargebackPart)] = ("chargeback", "ReportId"), [typeof(ChargebackCost)] = ("chargeback", "ReportId"),
        [typeof(RolePermission)] = ("role", "RoleId"), [typeof(RoleTimeScope)] = ("role", "RoleId"), [typeof(UserRole)] = ("user", "UserId"),
        [typeof(DrawingRevision)] = ("drawing", "DrawingId"), [typeof(PartBrand)] = ("part", "PartId"), [typeof(PartCustomer)] = ("part", "PartId"),
        [typeof(PartDrawingLink)] = ("part", "PartId"), [typeof(PartAssembly)] = ("part", "PartId"),
        [typeof(WorkInstructionRevision)] = ("work-instruction", "WorkInstructionId"),
        [typeof(Work.InspectionReportLine)] = ("inspection", "InspectionRequestId"),
        [typeof(Work.RepairProfilePart)] = ("repair-profile", "ProfileId"),
        [typeof(Work.DevelopmentNote)] = ("development", "PacketId"),
        [typeof(Work.DevelopmentDrawing)] = ("development", "PacketId"),
        [typeof(Work.DevelopmentLink)] = ("development", "PacketId"),
        [typeof(Forms.Built.FormDesignVersion)] = ("form-design", "DesignId"), [typeof(Forms.Built.FormEntrySignature)] = ("form-entry", "EntryId"),
        [typeof(Endpoints.DropdownValue)] = ("dropdown-list", "ListId"),
    };

    private const int BulkAbove = 150;

    private static readonly string[] LabelProps = ["Number", "RecordNo", "PartNumber", "DrawingNumber", "Name", "Title", "DisplayName", "Email", "Key", "Reference", "FileName"];

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        if (eventData.Context is TorqdDb db) BuildAsync(db).GetAwaiter().GetResult();
        return result;
    }

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken ct = default)
    {
        if (eventData.Context is TorqdDb db) await BuildAsync(db);
        return result;
    }

    private async Task BuildAsync(TorqdDb db)
    {
        db.ChangeTracker.DetectChanges();
        var scope = sp.GetRequiredService<AuditScope>();
        var current = sp.GetRequiredService<CurrentUser>();
        var entries = db.ChangeTracker.Entries().Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted).ToList();

        foreach (var e in entries.Where(e => e.Entity is AuditEntry))
        {
            var id = ((AuditEntry)e.Entity).Id;
            if (e.State == EntityState.Deleted || (e.State == EntityState.Modified && !scope.MayRewrite(id)))
                throw new InvalidOperationException("The change history can't be edited or deleted.");
        }

        await GuardLocksAsync(db, entries);

        var work = new List<(AuditEntry Row, List<Pending> Fields)>();
        foreach (var e in entries)
        {
            var clr = e.Entity.GetType();
            if (Skip.Contains(clr)) continue;
            if (clr == typeof(AppSetting) && (string?)e.Property("Key").CurrentValue == AuditTrail.SettingKey) continue;
            var fields = Fields(e);
            if (e.State == EntityState.Modified && fields.Count == 0) continue;

            var type = TypeNames.TryGetValue(clr, out var tn) ? tn : Kebab(clr.Name);
            var label = Label(e);
            var row = new AuditEntry
            {
                Action = e.State switch { EntityState.Added => "create", EntityState.Deleted => "delete", _ => "edit" },
                EntityType = type,
                EntityId = KeyText(e),
            };
            if (Parents.TryGetValue(clr, out var par) && e.Metadata.FindProperty(par.Prop) is { } pp
                && (e.State == EntityState.Deleted ? e.Property(par.Prop).OriginalValue : e.Property(par.Prop).CurrentValue) is Guid pid && pid != Guid.Empty)
            {
                row.ParentType = par.Type;
                row.ParentId = pid.ToString();
            }
            row.Summary = Summary(row.Action, type, label, fields);
            work.Add((row, fields));
        }
        if (work.Count == 0) return;

        // A bulk save (an import of hundreds of rows) is listed once per kind of record, with the first names, not as hundreds of lines.
        if (work.Count > BulkAbove)
        {
            work = work.GroupBy(w => (w.Row.Action, w.Row.EntityType)).Select(g =>
            {
                var first = g.First().Row;
                var type = first.EntityType.Replace('-', ' ');
                var verb = first.Action switch { "create" => "Created", "delete" => "Deleted", _ => "Changed" };
                var row = new AuditEntry { Action = first.Action, EntityType = first.EntityType, EntityId = "", Summary = $"{verb} {g.Count()} {type} records in one save" };
                var fields = g.Take(40).Select(w => new Pending(w.Row.Summary.Length > 120 ? w.Row.Summary[..120] : w.Row.Summary, null, null)).ToList();
                return (row, fields);
            }).ToList();
        }

        var who = scope.Actor(current.LoadedUser);
        if (who.Item1 is null && who.Item2 is null)
        {
            var cookie = current.CookieIdentity();
            who = (cookie.Id, string.Equals(cookie.Name, "Admin", StringComparison.OrdinalIgnoreCase) ? "Administrator" : cookie.Name);
        }

        var names = await ResolveAsync(sp, work.SelectMany(w => w.Fields));
        foreach (var (row, fields) in work)
        {
            row.UserId = who.Item1;
            row.UserName = who.Item2;
            var list = fields.Select(f => new AuditChange(f.Name, names.Text(f.Old), names.Text(f.New))).ToList();
            row.Changes = list.Count == 0 ? null : Pack(list);
            db.AuditEntries.Add(row);
            scope.AddAuto(row);
        }
    }

    // ---- completed (locked) records ----

    private static bool WasLocked(EntityEntry e) => e.Property("LockedAt").OriginalValue is not null;

    /// <summary>
    /// A completed Validation or Development record, and the file behind it, can't be changed or deleted by anyone. Setting the lock itself is allowed
    /// (it isn't locked yet when that save runs); the only change a locked filled form accepts is the bookkeeping for "Save to Files".
    /// </summary>
    private static async Task GuardLocksAsync(TorqdDb db, List<EntityEntry> entries)
    {
        static bool Changing(EntityEntry e) => e.State is EntityState.Modified or EntityState.Deleted;
        foreach (var e in entries.Where(Changing))
        {
            switch (e.Entity)
            {
                case FilledForm when WasLocked(e):
                    if (e.State == EntityState.Deleted || e.Properties.Any(p => p.IsModified && p.Metadata.Name is not ("SavedFileId" or "UpdatedAt" or "UpdatedByName")))
                        throw new LockedRecordException(RecordLock.Message);
                    break;
                case StoredFile when WasLocked(e):
                    if (e.State == EntityState.Deleted || e.Properties.Any(p => p.IsModified && !Equals(p.OriginalValue, p.CurrentValue)))
                        throw new LockedRecordException(RecordLock.Message);
                    break;
                case Forms.Built.FormEntry when WasLocked(e):
                    throw new LockedRecordException(RecordLock.Message);
            }
        }

        // New or changed versions of a locked file, and signatures on a locked record.
        var versionFiles = entries.Where(e => e.Entity is FileVersion).Select(e => ((FileVersion)e.Entity).FileId).Distinct().ToList();
        if (versionFiles.Count > 0 && await db.Files.AsNoTracking().AnyAsync(f => versionFiles.Contains(f.Id) && f.LockedAt != null))
            throw new LockedRecordException(RecordLock.Message);
        var signed = entries.Where(e => e.Entity is Forms.Built.FormEntrySignature).Select(e => e.State == EntityState.Deleted ? (Guid)e.Property("EntryId").OriginalValue! : ((Forms.Built.FormEntrySignature)e.Entity).EntryId).Distinct().ToList();
        if (signed.Count > 0 && await db.FormEntries.AsNoTracking().AnyAsync(x => signed.Contains(x.Id) && x.LockedAt != null))
            throw new LockedRecordException(RecordLock.Message);
    }

    // ---- what changed ----

    private sealed record Pending(string Name, object? Old, object? New);

    private static List<Pending> Fields(EntityEntry e)
    {
        var list = new List<Pending>();
        foreach (var p in e.Properties)
        {
            var name = p.Metadata.Name;
            if ((p.Metadata.IsPrimaryKey() && e.Metadata.FindPrimaryKey()!.Properties.Count == 1) || Ignored(name)) continue; // a link record's two ids are its content
            if (Parents.TryGetValue(e.Entity.GetType(), out var par) && name == par.Prop) continue; // the page already says which record this belongs to
            var secret = Secret(name) || (name == "Value" && e.Entity is AppSetting st && Secret(st.Key));
            switch (e.State)
            {
                case EntityState.Added:
                    if (secret || Blank(p.CurrentValue)) break;
                    Add(list, name, null, p.CurrentValue, e);
                    break;
                case EntityState.Deleted:
                    if (secret || Blank(p.OriginalValue)) break;
                    Add(list, name, p.OriginalValue, null, e);
                    break;
                default:
                    if (!p.IsModified) break;
                    if (secret) { if (!Equals(p.OriginalValue, p.CurrentValue)) list.Add(new Pending(Nice(name), "(hidden)", "(changed)")); break; }
                    Add(list, name, p.OriginalValue, p.CurrentValue, e);
                    break;
            }
        }
        return list;
    }

    private static void Add(List<Pending> list, string name, object? o, object? n, EntityEntry e)
    {
        if (name.EndsWith("Json", StringComparison.Ordinal) || (o is string os && n is string ns && LooksJson(os) && LooksJson(ns)) || (o is null && n is string n2 && LooksJson(n2)) || (n is null && o is string o2 && LooksJson(o2)))
        {
            foreach (var d in JsonDiff(o as string, n as string)) list.Add(new Pending($"{Nice(name.Replace("Json", ""))}: {d.F}".Trim().TrimStart(':', ' '), d.O, d.N));
            return;
        }
        var kind = FkKind(e.Entity.GetType(), name);
        if (Same(o, n)) return;
        list.Add(new Pending(Nice(name), kind is null ? o : new Fk(kind, o as Guid?), kind is null ? n : new Fk(kind, n as Guid?)));
    }

    internal sealed record Fk(string Kind, Guid? Id);

    private static bool Same(object? a, object? b) => Equals(a, b) || (Blank(a) && Blank(b)) || Format(a) == Format(b);
    private static bool Blank(object? v) => v is null || (v is string s && s.Length == 0) || (v is Guid g && g == Guid.Empty) || (v is bool b && !b) || (v is int i && i == 0) || (v is long l && l == 0) || (v is decimal d && d == 0) || (v is double db && db == 0);
    private static bool LooksJson(string s) { s = s.TrimStart(); return s.StartsWith('{') || s.StartsWith('['); }

    private static IEnumerable<AuditChange> JsonDiff(string? o, string? n)
    {
        var a = Flatten(o); var b = Flatten(n);
        foreach (var k in a.Keys.Union(b.Keys))
        {
            a.TryGetValue(k, out var x); b.TryGetValue(k, out var y);
            if ((x ?? "") != (y ?? "")) yield return new AuditChange(k, x, y);
        }
    }

    private static Dictionary<string, string> Flatten(string? json)
    {
        var d = new Dictionary<string, string>();
        if (string.IsNullOrWhiteSpace(json)) return d;
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind == JsonValueKind.Object)
                foreach (var p in doc.RootElement.EnumerateObject()) d[p.Name] = p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString() ?? "" : p.Value.GetRawText();
            else d["(value)"] = json;
        }
        catch (JsonException) { d["(value)"] = json; }
        return d;
    }

    private static bool Ignored(string n) =>
        n is "UpdatedAt" or "ModifiedAt" or "RowVersion" || n.StartsWith("UpdatedBy", StringComparison.Ordinal) || n.StartsWith("LastModified", StringComparison.Ordinal)
        || (n.EndsWith("Key", StringComparison.Ordinal) && n != "Key");

    private static bool Secret(string n) =>
        n.Contains("Hash", StringComparison.OrdinalIgnoreCase) || n.Contains("Secret", StringComparison.OrdinalIgnoreCase)
        || n.Contains("Token", StringComparison.OrdinalIgnoreCase) || n.Contains("Password", StringComparison.OrdinalIgnoreCase);

    // ---- naming ----

    private static string? FkKind(Type clr, string p)
    {
        if (p.EndsWith("ById", StringComparison.Ordinal) || p is "UserId" or "OwnerId" or "SignedByUserId") return "user";
        return p switch
        {
            "PartId" => "part", "DrawingId" => "drawing", "DrawingRevisionId" or "RevisionId" => "revision",
            "ProductLineId" or "FilterLineId" => "line", "TypeId" when clr == typeof(WorkOrder) => "wotype", "FilterTypeId" => "wotype",
            "ProjectId" => "project", "WorkOrderId" or "ResumeWorkOrderId" => "wo", "WorkInstructionId" => "wi",
            "FolderId" or "ParentId" => clr == typeof(Drawing) || clr == typeof(DrawingFolder) ? "dfolder"
                : clr == typeof(WorkInstruction) || clr == typeof(WorkInstructionFolder) ? "wifolder" : "folder",
            "FileId" or "SavedFileId" => "file", "CustomerId" => "customer", "BrandId" => "brand", "RoleId" or "TargetRoleId" => "role",
            "TemplateId" or "ValidationFormId" => "template", "DesignId" => "design",
            _ => null,
        };
    }

    private static string Label(EntityEntry e)
    {
        foreach (var n in LabelProps)
        {
            if (e.Metadata.FindProperty(n) is null) continue;
            var v = e.State == EntityState.Deleted ? e.Property(n).OriginalValue : e.Property(n).CurrentValue;
            if (v is string s && s.Length > 0) return s;
        }
        return "";
    }

    private static string KeyText(EntityEntry e)
    {
        var key = e.Metadata.FindPrimaryKey();
        return key is null ? "" : string.Join("/", key.Properties.Select(p => Convert.ToString(e.Property(p.Name).CurrentValue, CultureInfo.InvariantCulture)));
    }

    private static string Summary(string action, string type, string label, List<Pending> fields)
    {
        var what = type.Replace('-', ' ');
        var head = action switch { "create" => $"Created {what}", "delete" => $"Deleted {what}", _ => $"Changed {what}" };
        if (label.Length > 0) head += $" {label}";
        if (action == "edit" && fields.Count > 0) head += ": " + string.Join(", ", fields.Select(f => f.Name).Distinct().Take(8));
        return head.Length > 600 ? head[..600] : head;
    }

    private static string Nice(string pascal)
    {
        var s = Regex.Replace(pascal, "(?<=[a-z0-9])(?=[A-Z])", " ").Trim();
        if (s.EndsWith(" Id", StringComparison.Ordinal)) s = s[..^3];
        return s.Length == 0 ? pascal : char.ToUpperInvariant(s[0]) + s[1..].ToLowerInvariant();
    }

    private static string Kebab(string pascal) => Regex.Replace(pascal, "(?<=[a-z0-9])(?=[A-Z])", "-").ToLowerInvariant();

    internal static string? Format(object? v) => v switch
    {
        null => null,
        string s => s.Length == 0 ? null : s,
        bool b => b ? "Yes" : "No",
        DateTime d => d.TimeOfDay == TimeSpan.Zero ? d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : d.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " UTC",
        DateTimeOffset d => d.UtcDateTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " UTC",
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => v.ToString(),
    };

    private static string Pack(List<AuditChange> list)
    {
        var shown = list.Take(60).Select(c => c with { O = Cut(c.O), N = Cut(c.N) }).ToList();
        if (list.Count > shown.Count) shown.Add(new AuditChange($"(and {list.Count - shown.Count} more)", null, null));
        return JsonSerializer.Serialize(shown, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull });
    }

    private static string? Cut(string? s) => s is { Length: > 400 } ? s[..400] + "…" : s;

    // ---- linked record names (a part's number instead of its id) ----

    internal sealed class IdText { public Guid Id { get; set; } public string? Text { get; set; } }

    internal sealed class Names
    {
        public readonly Dictionary<(string, Guid), string> Map = new();
        public string? Text(object? v) => v switch
        {
            Fk fk => fk.Id is not { } id || id == Guid.Empty ? null : Map.TryGetValue((fk.Kind, id), out var n) ? n : "(linked record)",
            _ => Format(v),
        };
    }

    private static async Task<Names> ResolveAsync(IServiceProvider sp, IEnumerable<Pending> fields)
    {
        var names = new Names();
        var need = fields.SelectMany(f => new[] { f.Old, f.New }).OfType<Fk>().Where(f => f.Id is { } g && g != Guid.Empty)
            .GroupBy(f => f.Kind).ToDictionary(g => g.Key, g => g.Select(f => f.Id!.Value).Distinct().ToList());
        if (need.Count == 0) return names;
        // A second, read-only connection: the one doing the save can't run queries while it saves.
        await using var db = new TorqdDb(sp.GetRequiredService<DbContextOptions<TorqdDb>>());
        foreach (var (kind, ids) in need)
        {
            IQueryable<IdText>? q = kind switch
            {
                "user" => db.Users.Where(x => ids.Contains(x.Id)).Select(x => new IdText { Id = x.Id, Text = x.Email == "admin@torqd.com" ? "Administrator" : x.DisplayName }),
                "part" => db.Parts.Where(x => ids.Contains(x.Id)).Select(x => new IdText { Id = x.Id, Text = x.PartNumber }),
                "drawing" => db.Drawings.Where(x => ids.Contains(x.Id)).Select(x => new IdText { Id = x.Id, Text = x.DrawingNumber }),
                "revision" => db.DrawingRevisions.Where(x => ids.Contains(x.Id)).Select(x => new IdText { Id = x.Id, Text = x.Revision }),
                "line" => db.ProductLines.Where(x => ids.Contains(x.Id)).Select(x => new IdText { Id = x.Id, Text = x.Name }),
                "wotype" => db.WorkOrderTypes.Where(x => ids.Contains(x.Id)).Select(x => new IdText { Id = x.Id, Text = x.Name }),
                "project" => db.Projects.Where(x => ids.Contains(x.Id)).Select(x => new IdText { Id = x.Id, Text = x.Name }),
                "wo" => db.WorkOrders.Where(x => ids.Contains(x.Id)).Select(x => new IdText { Id = x.Id, Text = x.Number }),
                "wi" => db.WorkInstructions.Where(x => ids.Contains(x.Id)).Select(x => new IdText { Id = x.Id, Text = x.Number }),
                "folder" => db.Folders.Where(x => ids.Contains(x.Id)).Select(x => new IdText { Id = x.Id, Text = x.Name }),
                "dfolder" => db.DrawingFolders.Where(x => ids.Contains(x.Id)).Select(x => new IdText { Id = x.Id, Text = x.Name }),
                "wifolder" => db.WorkInstructionFolders.Where(x => ids.Contains(x.Id)).Select(x => new IdText { Id = x.Id, Text = x.Name }),
                "file" => db.Files.Where(x => ids.Contains(x.Id)).Select(x => new IdText { Id = x.Id, Text = x.Name }),
                "customer" => db.Customers.Where(x => ids.Contains(x.Id)).Select(x => new IdText { Id = x.Id, Text = x.Name }),
                "brand" => db.Brands.Where(x => ids.Contains(x.Id)).Select(x => new IdText { Id = x.Id, Text = x.Name }),
                "role" => db.Roles.Where(x => ids.Contains(x.Id)).Select(x => new IdText { Id = x.Id, Text = x.Name }),
                "template" => db.FormTemplates.Where(x => ids.Contains(x.Id)).Select(x => new IdText { Id = x.Id, Text = x.Title }),
                "design" => db.FormDesigns.Where(x => ids.Contains(x.Id)).Select(x => new IdText { Id = x.Id, Text = x.Title }),
                _ => null,
            };
            if (q is null) continue;
            foreach (var r in await q.AsNoTracking().ToListAsync())
                if (!string.IsNullOrEmpty(r.Text)) names.Map[(kind, r.Id)] = r.Text!;
        }
        return names;
    }
}

/// <summary>What the screens get for one history line.</summary>
public static class AuditView
{
    private static readonly JsonSerializerOptions Opts = new() { PropertyNameCaseInsensitive = true };

    public static object Of(AuditEntry a) => new
    {
        a.Id, a.At, a.UserName, a.Action, a.EntityType, a.EntityId, a.Summary, a.ParentType, a.ParentId,
        Changes = string.IsNullOrEmpty(a.Changes) ? new List<AuditChange>() : JsonSerializer.Deserialize<List<AuditChange>>(a.Changes, Opts) ?? new List<AuditChange>(),
    };
}
