using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Endpoints;
using Torqd.Api.Files;
using Torqd.Api.Services;

namespace Torqd.Api.Reports.Quality;

/// <summary>
/// Monthly quality reports (Shawn's TMP-ENG-001 template): one per month, filled from the uploaded trackers and typed in where no file covers it.
/// Carried over from Sequfloh. Nothing is filled from TORQ'D's own records; a blank stays blank until a file or a person fills it.
/// </summary>
public sealed class MonthlyQualityService(TorqdDb db, IFileStore storage, CurrentUser current, AuditTrail audit)
{
    const string Entity = "monthly-quality-report";
    public const long MaxBytes = 20 * 1024 * 1024;
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<IReadOnlyList<object>> ListAsync(CancellationToken ct)
    {
        var rows = await db.MonthlyQualityReports.AsNoTracking().OrderByDescending(r => r.Year).ThenByDescending(r => r.Month).ToListAsync(ct);
        return rows.Select(r => (object)new
        {
            r.Id, r.Year, r.Month, Title = MonthlyReportLayout.Title(r.Year, r.Month), r.Status, r.FlatRate, r.UpdatedAt, r.CreatedByName, r.FinalizedAt, r.FinalizedByName,
        }).ToList();
    }

    public static object Sources() => MonthlySourceCatalog.All.Select(p => new { p.Type, p.Label, p.Hint, p.Ready, extensions = p.Extensions, fills = p.Fills });

    public async Task<IReadOnlyList<object>> PeopleAsync(CancellationToken ct) =>
        await db.Users.AsNoTracking().Where(u => u.IsActive).OrderBy(u => u.DisplayName).Select(u => (object)new { u.Id, u.DisplayName }).ToListAsync(ct);

    public async Task<object?> GetAsync(Guid id, CancellationToken ct) =>
        await db.MonthlyQualityReports.FirstOrDefaultAsync(r => r.Id == id, ct) is { } r ? await DetailAsync(r, ct) : null;

    async Task<string> MeAsync() => (await current.GetAsync())?.DisplayName ?? "";

    public async Task<object> CreateAsync(int year, int month, bool copyText, CancellationToken ct)
    {
        CheckMonth(year, month);
        if (await db.MonthlyQualityReports.AnyAsync(r => r.Year == year && r.Month == month, ct))
            throw new AppException($"A monthly quality report for {MonthlyReportLayout.Name(month)} {year} already exists.");
        var body = new MonthlyReportBody { DocumentDate = MonthlyReportIdentity.LastDay(year, month) };
        var copied = false;
        var prev = Previous(year, month);
        var earlier = await db.MonthlyQualityReports.AsNoTracking().FirstOrDefaultAsync(r => r.Year == prev.Year && r.Month == prev.Month, ct);
        if (copyText && earlier is not null)
        {
            MonthlyReportMath.CopyText(Read(earlier), body);
            body.DocumentDate = MonthlyReportIdentity.LastDay(year, month);
            copied = true;
        }
        var report = new MonthlyQualityReport { Year = year, Month = month, Status = "Draft", FlatRate = 75m, Body = Write(body), CreatedByName = await MeAsync() };
        db.MonthlyQualityReports.Add(report);
        await db.SaveChangesAsync(ct);
        var title = MonthlyReportLayout.Title(year, month);
        await audit.RecordAsync("create", Entity, report.Id.ToString(),
            copied ? $"Created {title}, copying the text from {MonthlyReportLayout.Title(earlier!.Year, earlier.Month)}." : $"Created {title}.");
        return await DetailAsync(report, ct);
    }

    public async Task<object?> UpdateAsync(Guid id, MonthlyReportBody incoming, decimal flatRate, CancellationToken ct)
    {
        var report = await db.MonthlyQualityReports.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (report is null) return null;
        EnsureDraft(report);
        if (flatRate <= 0 || flatRate > 100000) throw new AppException("The flat rate must be greater than zero.");
        var before = Read(report);
        var clean = Clean(incoming, before);
        if (clean.ApprovedById is Guid approver)
        {
            var name = await db.Users.AsNoTracking().Where(u => u.Id == approver && u.IsActive).Select(u => u.DisplayName).FirstOrDefaultAsync(ct);
            if (string.IsNullOrWhiteSpace(name)) throw new AppException("Choose an active person for Approved By.");
            clean.ApprovedByName = name;
        }
        else clean.ApprovedByName = "";
        var notes = new List<string>();
        foreach (var (key, origin) in clean.Origin)
        {
            var now = MonthlyReportMath.CanonOf(clean, key);
            var was = MonthlyReportMath.CanonOf(before, key);
            if (now == was) { origin.Overridden = now != origin.Computed && origin.Computed.Length > 0; continue; }
            origin.Overridden = now != origin.Computed;
            var label = MonthlyReportFields.Labels.TryGetValue(key, out var nice) ? nice : key;
            if (origin.Overridden) notes.Add($"Changed {label} from {Display(origin.Computed)} (imported from {origin.FileName}) to {Display(now)}.");
            else if (was != origin.Computed && now == origin.Computed) notes.Add($"Restored {label} to {Display(origin.Computed)}, the value imported from {origin.FileName}.");
        }
        foreach (var heading in MonthlyReportMath.ChangedSections(before, clean, report.FlatRate, flatRate))
            notes.Add(heading == "document header" ? "Edited the document header." : $"Edited section {heading}.");
        report.FlatRate = flatRate;
        report.Body = Write(clean);
        report.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        var title = MonthlyReportLayout.Title(report.Year, report.Month);
        foreach (var n in notes) await audit.RecordAsync("edit", Entity, report.Id.ToString(), $"{title}: {n}");
        return await DetailAsync(report, ct);
    }

    public async Task<object?> UploadAsync(Guid id, string type, string fileName, string contentType, byte[] bytes, CancellationToken ct)
    {
        var report = await db.MonthlyQualityReports.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (report is null) return null;
        EnsureDraft(report);
        var parser = MonthlySourceCatalog.Find(type) ?? ImageKind(type) ?? throw new AppException("Choose a source file type.");
        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        if (bytes.Length == 0) throw new AppException("Choose a file.");
        if (bytes.Length > MaxBytes) throw new AppException("Files are limited to 20 MB.");
        var title = MonthlyReportLayout.Title(report.Year, report.Month);
        if (parser is ImageSlot slot)
        {
            if (!slot.Extensions.Contains(ext)) throw new AppException("Use a PNG, JPEG or WebP picture.");
            var jpeg = ReportPhoto.BaselineJpeg(bytes, out var error) ?? throw new AppException(error ?? "That file is not a picture the report can show.");
            var stored = await StoreAsync(report, jpeg, "image/jpeg", fileName, slot.Type, ct);
            var body = Read(report);
            SetImage(body, slot.Type, stored.StorageKey);
            report.Body = Write(body); report.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
            await audit.RecordAsync("edit", Entity, report.Id.ToString(), $"Uploaded {slot.Label} {Path.GetFileName(fileName)} for {title}.");
            return await DetailAsync(report, ct);
        }
        if (!parser.Extensions.Contains(ext)) throw new AppException($"Use a {string.Join(" or ", parser.Extensions)} file for {parser.Label}.");
        SourceImport import;
        await using (var ms = new MemoryStream(bytes)) import = parser.Read(ms, report.Year, report.Month);
        var file = await StoreAsync(report, bytes, contentType, fileName, parser.Type, ct);
        file.Result = JsonSerializer.Serialize(new
        {
            import.Applied, import.Note, import.IncludedRows, import.DistinctCount, import.SkippedTotal, import.OutsideMonth,
            import.Warnings, import.Skipped, tabs = import.Tabs.Select(t => new { t.Tab, t.HeaderRow, t.Headers }),
        }, Json);
        string sentence;
        if (import.Applied)
        {
            var body = Read(report);
            var kept = new List<string>();
            foreach (var (key, canon) in import.Fields)
            {
                body.Origin.TryGetValue(key, out var existing);
                if (existing?.Overridden == true)
                {
                    existing.Computed = canon; existing.FileId = file.Id; existing.FileName = file.FileName; existing.FileType = import.FileType;
                    existing.Tab = import.FieldTabs.TryGetValue(key, out var keptTab) ? keptTab : import.Tab;
                    kept.Add(MonthlyReportFields.Labels.TryGetValue(key, out var nice) ? nice : key);
                    continue;
                }
                MonthlyReportMath.Assign(body, key, canon, import.FirstArticle, import.TopParts, import.Vehicles);
                body.Origin[key] = new FieldOrigin
                {
                    FileType = import.FileType, FileName = file.FileName, FileId = file.Id,
                    Tab = import.FieldTabs.TryGetValue(key, out var tab) ? tab : import.Tab, Computed = canon, Overridden = false,
                };
            }
            report.Body = Write(body);
            var filled = import.Fields.Keys.Select(k => MonthlyReportFields.Labels.TryGetValue(k, out var nice) ? nice : k).ToList();
            sentence = filled.Count == 0 ? $"Uploaded {parser.Label} {file.FileName} for {title}. No totals were filled."
                : $"Uploaded {parser.Label} {file.FileName} for {title} and filled {string.Join(", ", filled)}.";
            if (kept.Count > 0) sentence += $" Left the overridden {(kept.Count == 1 ? "value" : "values")} for {string.Join(", ", kept)}.";
        }
        else sentence = $"Uploaded {parser.Label} {file.FileName} for {title}. {import.Note}";
        report.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        await audit.RecordAsync("edit", Entity, report.Id.ToString(), sentence);
        return await DetailAsync(report, ct);
    }

    /// <summary>Finalize and Delete take turns, so a draft can't be deleted while any month whose trend uses it is being finalized.</summary>
    Task LockFinalsAsync(CancellationToken ct) => db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(7210391)", ct);

    public async Task<object?> FinalizeAsync(Guid id, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await LockFinalsAsync(ct);
        var report = await db.MonthlyQualityReports.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (report is null) return null;
        if (report.Status == "Final") throw new AppException("This report is already final.");
        var me = await current.GetAsync();
        report.Status = "Final"; report.FinalizedAt = DateTime.UtcNow; report.FinalizedById = me?.Id; report.FinalizedByName = me?.DisplayName;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        await audit.RecordAsync("edit", Entity, report.Id.ToString(), $"Finalized {MonthlyReportLayout.Title(report.Year, report.Month)}.");
        return await DetailAsync(report, ct);
    }

    public async Task<object?> ReopenAsync(Guid id, string? reason, CancellationToken ct)
    {
        var report = await db.MonthlyQualityReports.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (report is null) return null;
        if (report.Status != "Final") throw new AppException("This report is not final.");
        var why = (reason ?? "").Trim();
        if (why.Length == 0) throw new AppException("Enter a reason to reopen the report.");
        report.Status = "Draft"; report.ReopenedAt = DateTime.UtcNow; report.ReopenedById = (await current.GetAsync())?.Id;
        report.ReopenReason = why.Length > 2000 ? why[..2000] : why;
        await db.SaveChangesAsync(ct);
        await audit.RecordAsync("edit", Entity, report.Id.ToString(), $"Reopened {MonthlyReportLayout.Title(report.Year, report.Month)}. Reason: {report.ReopenReason}");
        return await DetailAsync(report, ct);
    }

    public async Task<object?> DeleteAsync(Guid id, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await LockFinalsAsync(ct);
        var report = await db.MonthlyQualityReports.FirstOrDefaultAsync(r => r.Id == id, ct);
        if (report is null) return null;
        if (report.Status == "Final") throw new AppException("A final report stays as the record for that month. Reopen it first to delete it.");
        var finals = await db.MonthlyQualityReports.AsNoTracking().Where(r => r.Status == "Final").Select(r => new { r.Year, r.Month }).ToListAsync(ct);
        if (finals.FirstOrDefault(f => MonthlyReportMath.Window(f.Year, f.Month).Contains((report.Year, report.Month))) is { } later)
            throw new AppException($"The final {MonthlyReportLayout.Title(later.Year, later.Month)} uses this month in its trend. Reopen it first to delete this draft.");
        var body = Read(report);
        var keys = await db.MonthlyReportFiles.Where(f => f.ReportId == id).Select(f => f.StorageKey).ToListAsync(ct);
        keys.AddRange(new[] { body.TrendImageKey, body.HighReturnImageKey, body.VehicleImageKey, body.EmailImageKey }.OfType<string>());
        var title = MonthlyReportLayout.Title(report.Year, report.Month);
        db.MonthlyQualityReports.Remove(report);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        foreach (var k in keys.Distinct()) { try { await storage.DeleteAsync(k, ct); } catch { /* the record is gone; a stray stored copy is harmless */ } }
        await audit.RecordAsync("delete", Entity, id.ToString(), $"Deleted the draft {title}.");
        return new { id };
    }

    public async Task<byte[]?> ImageAsync(Guid id, string slot, CancellationToken ct)
    {
        var report = await db.MonthlyQualityReports.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, ct);
        if (report is null) return null;
        var body = Read(report);
        if (await StoredJpegAsync(ImageKey(body, slot), ct) is { } stored) return stored;
        var images = await PicturesAsync(body, await TrendOf(report, body, ct), ct);
        return images.TryGetValue(slot, out var generated) ? generated : MonthlyReportCharts.Note(slot, "No picture.");
    }

    public async Task<(byte[] Bytes, string Name)?> ExportAsync(Guid id, bool pdf, CancellationToken ct)
    {
        var report = await db.MonthlyQualityReports.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, ct);
        if (report is null) return null;
        var body = Read(report);
        var trend = await TrendOf(report, body, ct);
        var blocks = MonthlyReportLayout.Build(report.Year, report.Month, body, report.FlatRate, trend);
        var images = await PicturesAsync(body, trend, ct);
        var title = MonthlyReportLayout.Title(report.Year, report.Month);
        var identity = MonthlyReportIdentity.From(body, report.Year, report.Month);
        var bytes = pdf ? MonthlyReportExport.Pdf(identity, blocks, images) : MonthlyReportExport.Docx(identity, blocks, images);
        await audit.RecordAsync("export", Entity, report.Id.ToString(), pdf ? $"Exported {title} as a PDF." : $"Exported {title} as a Word document.");
        var safe = title.Replace(" ", "_");
        return (bytes, pdf ? safe + ".pdf" : safe + ".docx");
    }

    async Task<byte[]?> StoredJpegAsync(string? key, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(key)) return null;
        try
        {
            await using var stream = await storage.OpenReadAsync(key, ct);
            using var ms = new MemoryStream();
            await stream.CopyToAsync(ms, ct);
            return ReportPhoto.BaselineJpeg(ms.ToArray(), out _);
        }
        catch (Exception e) when (e is not OperationCanceledException) { return null; } // a missing picture falls back to the generated one
    }

    async Task<Dictionary<string, byte[]>> PicturesAsync(MonthlyReportBody body, List<TrendMonth> trend, CancellationToken ct)
    {
        var map = new Dictionary<string, byte[]>();
        async Task Put(string slot, string? key, byte[] generated) => map[slot] = await StoredJpegAsync(key, ct) ?? generated;
        await Put("trend", body.TrendImageKey, MonthlyReportCharts.Trend(trend));
        await Put("high-return", body.HighReturnImageKey, MonthlyReportCharts.HighReturn(body.TopParts.Select(p => (p.PartNumber, (double)p.TotalClaims)).ToList()));
        await Put("vehicles", body.VehicleImageKey, MonthlyReportCharts.Vehicles(body.VehicleModels.Select(v => (v.Name, (double)v.Count)).ToList()));
        await Put("email-issues", body.EmailImageKey, MonthlyReportCharts.Note("OR/NAPA email issues", "No email issues picture uploaded."));
        return map;
    }

    async Task<List<TrendMonth>> TrendOf(MonthlyQualityReport report, MonthlyReportBody body, CancellationToken ct)
    {
        var window = MonthlyReportMath.Window(report.Year, report.Month);
        var keys = window.Select(w => w.Year * 100 + w.Month).ToHashSet();
        var rows = await db.MonthlyQualityReports.AsNoTracking().Where(r => r.Id != report.Id).ToListAsync(ct);
        var saved = rows.Where(r => keys.Contains(r.Year * 100 + r.Month)).Select(r => (r.Year, r.Month, Read(r))).ToList();
        return MonthlyReportMath.Trend(report.Year, report.Month, body, saved);
    }

    async Task<object> DetailAsync(MonthlyQualityReport report, CancellationToken ct)
    {
        var body = Read(report);
        var trend = await TrendOf(report, body, ct);
        var blocks = MonthlyReportLayout.Build(report.Year, report.Month, body, report.FlatRate, trend);
        var files = await db.MonthlyReportFiles.AsNoTracking().Where(f => f.ReportId == report.Id).OrderByDescending(f => f.CreatedAt).ToListAsync(ct);
        return new
        {
            report.Id, report.Year, report.Month, Title = MonthlyReportLayout.Title(report.Year, report.Month), report.Status, report.FlatRate, RowVersion = 0,
            report.CreatedAt, report.CreatedByName, report.UpdatedAt, report.FinalizedAt, report.FinalizedByName, report.ReopenedAt, report.ReopenReason,
            body,
            trend = trend.Select(t => new { t.Year, t.Month, t.Label, t.Current, t.HasReport, t.TotalClaims, t.ProductAlerts, t.TotalAmount, t.PartsAmount, t.LaborAmount, t.Ratio, t.Mttf, t.Median }),
            outline = blocks.Select(Block),
            files = files.Select(f => new { f.Id, f.FileType, f.FileName, f.SizeBytes, uploadedAt = f.CreatedAt, f.UploadedByName, f.ReportingCutoff, result = ParseResult(f.Result) }),
            calculated = new
            {
                potentialLiability = MonthlyReportMath.Liability(body.TotalClaimsRaw, report.FlatRate),
                approvedLiability = MonthlyReportMath.Liability(body.ClaimsApproved, report.FlatRate),
                deniedSavings = MonthlyReportMath.Liability(body.ClaimsDenied, report.FlatRate),
                ratio = MonthlyReportMath.Ratio(body.LaborAmountRequested, body.PartsAmountRequested),
                faiTotal = MonthlyReportMath.FaiTotal(body.FirstArticle),
            },
        };
    }

    static object Block(ReportBlock b) => b switch
    {
        ReportTitle t => new { kind = "title", text = t.Text },
        ReportHeading h => new { kind = h.Level == 2 ? "h2" : "h3", text = h.Text },
        ReportLine l => new { kind = "line", text = l.Text },
        ReportBullets x => new { kind = "bullets", items = x.Items },
        ReportTable t => new { kind = "table", headers = t.Headers, rows = t.Rows },
        ReportPicture p => new { kind = "image", slot = p.Slot },
        ReportStatus s => new { kind = "status", text = s.Value },
        _ => new { kind = "line", text = "" },
    };

    static JsonElement ParseResult(string json)
    {
        try { return JsonSerializer.Deserialize<JsonElement>(string.IsNullOrWhiteSpace(json) ? "{}" : json); }
        catch (JsonException) { return JsonSerializer.Deserialize<JsonElement>("{}"); }
    }

    async Task<MonthlyReportFile> StoreAsync(MonthlyQualityReport report, byte[] bytes, string? contentType, string fileName, string fileType, CancellationToken ct)
    {
        var file = new MonthlyReportFile
        {
            ReportId = report.Id, Year = report.Year, Month = report.Month, FileType = fileType,
            FileName = Path.GetFileName(fileName), ContentType = string.IsNullOrWhiteSpace(contentType) ? "application/octet-stream" : contentType,
            SizeBytes = bytes.Length, UploadedByName = await MeAsync(),
            ReportingCutoff = new DateOnly(report.Year, report.Month, 1).AddMonths(1),
            StorageKey = StorageKeys.New(),
        };
        await using var ms = new MemoryStream(bytes);
        await storage.PutAsync(file.StorageKey, ms, file.ContentType, ct);
        db.MonthlyReportFiles.Add(file);
        return file;
    }

    static void SetImage(MonthlyReportBody body, string type, string key)
    {
        switch (type)
        {
            case "chart-trend": body.TrendImageKey = key; break;
            case "chart-high-return": body.HighReturnImageKey = key; break;
            case "chart-vehicles": body.VehicleImageKey = key; break;
            case "email-issues": body.EmailImageKey = key; break;
        }
    }

    static string? ImageKey(MonthlyReportBody body, string slot) => slot switch
    {
        "trend" => body.TrendImageKey,
        "high-return" => body.HighReturnImageKey,
        "vehicles" => body.VehicleImageKey,
        "email-issues" => body.EmailImageKey,
        _ => null,
    };

    static ImageSlot? ImageKind(string type) => type switch
    {
        "chart-trend" => new ImageSlot("chart-trend", "trend chart", [".png", ".jpg", ".jpeg", ".webp"]),
        "chart-high-return" => new ImageSlot("chart-high-return", "high-return chart", [".png", ".jpg", ".jpeg", ".webp"]),
        "chart-vehicles" => new ImageSlot("chart-vehicles", "vehicle model chart", [".png", ".jpg", ".jpeg", ".webp"]),
        "email-issues" => new ImageSlot("email-issues", "OR/NAPA email issues picture", [".png", ".jpg", ".jpeg", ".webp"]),
        _ => null,
    };

    static string Display(string canon) => canon.Length == 0 ? "blank" : canon;

    static MonthlyReportBody Clean(MonthlyReportBody incoming, MonthlyReportBody stored)
    {
        incoming.Origin = stored.Origin;
        incoming.CriticalRisks ??= [];
        incoming.TopParts ??= [];
        incoming.VehicleModels ??= [];
        incoming.RootCause ??= [];
        incoming.Recommendations ??= [];
        incoming.FirstArticle ??= [];
        incoming.Ncrs ??= [];
        incoming.Fitment ??= [];
        incoming.ProductInfo ??= [];
        incoming.TrendImageKey = stored.TrendImageKey;
        incoming.HighReturnImageKey = stored.HighReturnImageKey;
        incoming.VehicleImageKey = stored.VehicleImageKey;
        incoming.EmailImageKey = stored.EmailImageKey;
        incoming.DocumentId = Trim(string.IsNullOrWhiteSpace(incoming.DocumentId) ? MonthlyReportIdentity.DefaultId : incoming.DocumentId, 40);
        incoming.DocumentRevision = Trim(string.IsNullOrWhiteSpace(incoming.DocumentRevision) ? MonthlyReportIdentity.DefaultRevision : incoming.DocumentRevision, 20);
        incoming.DocumentTitle = Trim(string.IsNullOrWhiteSpace(incoming.DocumentTitle) ? MonthlyReportIdentity.DefaultTitle : incoming.DocumentTitle, 200);
        incoming.DocumentDate = string.IsNullOrWhiteSpace(incoming.DocumentDate) ? stored.DocumentDate : incoming.DocumentDate.Trim();
        incoming.DepartmentStatus = (incoming.DepartmentStatus ?? "").Trim();
        if (incoming.DepartmentStatus.Length > 0 && incoming.DepartmentStatus is not ("Green" or "Yellow" or "Red"))
            throw new AppException("Status of Department must be Green, Yellow or Red.");
        incoming.PrimaryAchievement = Trim(incoming.PrimaryAchievement, 8000);
        incoming.AlertNotes = Trim(incoming.AlertNotes, 8000);
        incoming.Quarantine = Trim(incoming.Quarantine, 8000);
        incoming.Recalls = Trim(incoming.Recalls, 8000);
        incoming.Collabtic = Trim(incoming.Collabtic, 8000);
        incoming.FieldQuestion = Trim(incoming.FieldQuestion, 8000);
        incoming.BlackLabelPallets = Trim(incoming.BlackLabelPallets, 8000);
        incoming.ClaimsPendingNote = Trim(incoming.ClaimsPendingNote, 2000);
        incoming.FitmentIntro = Trim(incoming.FitmentIntro, 2000);
        incoming.CriticalRisks = incoming.CriticalRisks.Select(s => Trim(s, 2000)).Where(s => s.Length > 0).Take(30).ToList();
        incoming.TopParts = incoming.TopParts.Where(p => !string.IsNullOrWhiteSpace(p.PartNumber) || p.TotalClaims != 0).Take(10).ToList();
        if (incoming.TopParts.Count > 10) throw new AppException("Top returning parts holds up to 10 rows.");
        incoming.VehicleModels = incoming.VehicleModels.Where(v => !string.IsNullOrWhiteSpace(v.Name)).Take(20).ToList();
        incoming.RootCause = incoming.RootCause.Where(n => !string.IsNullOrWhiteSpace(n.Label) || !string.IsNullOrWhiteSpace(n.Text)).Take(20).ToList();
        incoming.Recommendations = incoming.Recommendations.Where(n => !string.IsNullOrWhiteSpace(n.Label) || !string.IsNullOrWhiteSpace(n.Text)).Take(20).ToList();
        incoming.FirstArticle = incoming.FirstArticle.Where(r => !string.IsNullOrWhiteSpace(r.Category) && !r.Category.Trim().Equals("Total", StringComparison.OrdinalIgnoreCase)).Take(30).ToList();
        incoming.Ncrs = incoming.Ncrs.Where(n => !string.IsNullOrWhiteSpace(n.Number) || !string.IsNullOrWhiteSpace(n.Defect)).Take(50).ToList();
        incoming.Fitment = incoming.Fitment.Where(p => !string.IsNullOrWhiteSpace(p.Problem) || !string.IsNullOrWhiteSpace(p.Response)).Take(30).ToList();
        incoming.ProductInfo = incoming.ProductInfo.Where(p => !string.IsNullOrWhiteSpace(p.Problem) || !string.IsNullOrWhiteSpace(p.Response)).Take(30).ToList();
        return incoming;
    }

    static string Trim(string? s, int max)
    {
        var t = (s ?? "").Trim();
        return t.Length <= max ? t : t[..max];
    }

    static void CheckMonth(int year, int month)
    {
        if (month is < 1 or > 12 || year is < 2000 or > 2100) throw new AppException("Choose a month and a year.");
    }

    static (int Year, int Month) Previous(int year, int month) => month == 1 ? (year - 1, 12) : (year, month - 1);

    static void EnsureDraft(MonthlyQualityReport report)
    {
        if (report.Status == "Final") throw new AppException("This report is final. Reopen it before changing it.");
    }

    static MonthlyReportBody Read(MonthlyQualityReport report)
    {
        try { return JsonSerializer.Deserialize<MonthlyReportBody>(string.IsNullOrWhiteSpace(report.Body) ? "{}" : report.Body, Json) ?? new(); }
        catch (JsonException) { return new(); }
    }
    static string Write(MonthlyReportBody body) => JsonSerializer.Serialize(body, Json);

    sealed class ImageSlot(string type, string label, string[] extensions) : IMonthlySourceParser
    {
        public string Type => type;
        public string Label => label;
        public string Hint => "Replaces the generated picture.";
        public bool Ready => true;
        public IReadOnlyList<string> Extensions => extensions;
        public IReadOnlyList<string> Fills => [];
        public SourceImport Read(Stream content, int year, int month) => new();
    }
}

public record MqrCreate(int Year, int Month, bool CopyText = false);
public record MqrSave(MonthlyReportBody Body, decimal FlatRate, uint RowVersion = 0);
public record MqrReopen(string? Reason);

public static class MonthlyQualityEndpoints
{
    static async Task<IResult> Run(Func<Task<object?>> fn)
    {
        try { return await fn() is { } r ? Results.Ok(r) : Results.NotFound(); }
        catch (AppException e) { return Validate.Problem(e.Message); }
    }

    public static void MapMonthlyQuality(WebApplication app)
    {
        var g = app.MapGroup("/api/reports/quality");
        g.MapGet("/sources", () => Results.Ok(MonthlyQualityService.Sources())).RequireAny(Permissions.ReportsView);
        g.MapGet("/people", (MonthlyQualityService s, CancellationToken ct) => Run(async () => await s.PeopleAsync(ct))).RequireAny(Permissions.ReportsView);
        g.MapGet("", (MonthlyQualityService s, CancellationToken ct) => Run(async () => await s.ListAsync(ct))).RequireAny(Permissions.ReportsView);
        g.MapGet("/{id:guid}", (Guid id, MonthlyQualityService s, CancellationToken ct) => Run(() => s.GetAsync(id, ct))).RequireAny(Permissions.ReportsView);
        g.MapPost("", (MqrCreate r, MonthlyQualityService s, CancellationToken ct) => Run(async () => await s.CreateAsync(r.Year, r.Month, r.CopyText, ct))).RequireAny(Permissions.ReportsEdit);
        g.MapPut("/{id:guid}", (Guid id, MqrSave r, MonthlyQualityService s, CancellationToken ct) => Run(() => s.UpdateAsync(id, r.Body ?? new MonthlyReportBody(), r.FlatRate, ct))).RequireAny(Permissions.ReportsEdit);
        g.MapPost("/{id:guid}/finalize", (Guid id, MonthlyQualityService s, CancellationToken ct) => Run(() => s.FinalizeAsync(id, ct))).RequireAny(Permissions.ReportsEdit);
        g.MapDelete("/{id:guid}", (Guid id, MonthlyQualityService s, CancellationToken ct) => Run(() => s.DeleteAsync(id, ct))).RequireAny(Permissions.ReportsDelete);
        g.MapPost("/{id:guid}/reopen", (Guid id, MqrReopen r, MonthlyQualityService s, CancellationToken ct) => Run(() => s.ReopenAsync(id, r.Reason, ct))).RequireAny(Permissions.ReportsEdit);
        g.MapPost("/{id:guid}/sources", async (Guid id, HttpRequest request, MonthlyQualityService s, CancellationToken ct) =>
        {
            if (!request.HasFormContentType) return Validate.Problem("Send the file as a form upload.");
            var form = await request.ReadFormAsync(ct);
            if (form.Files.GetFile("file") is not { Length: > 0 } file) return Validate.Problem("Choose a file.");
            if (file.Length > MonthlyQualityService.MaxBytes) return Validate.Problem("Files are limited to 20 MB.");
            await using var ms = new MemoryStream();
            await file.CopyToAsync(ms, ct);
            return await Run(() => s.UploadAsync(id, form["type"].ToString(), file.FileName, file.ContentType, ms.ToArray(), ct));
        }).RequireAny(Permissions.ReportsEdit);
        g.MapGet("/{id:guid}/pdf", async (Guid id, MonthlyQualityService s, CancellationToken ct) =>
            await s.ExportAsync(id, true, ct) is { } x ? Results.File(x.Bytes, "application/pdf", x.Name) : Results.NotFound()).RequireAny(Permissions.ReportsView);
        g.MapGet("/{id:guid}/docx", async (Guid id, MonthlyQualityService s, CancellationToken ct) =>
            await s.ExportAsync(id, false, ct) is { } x ? Results.File(x.Bytes, "application/vnd.openxmlformats-officedocument.wordprocessingml.document", x.Name) : Results.NotFound()).RequireAny(Permissions.ReportsView);
        g.MapGet("/{id:guid}/images/{slot}", async (Guid id, string slot, MonthlyQualityService s, CancellationToken ct) =>
            await s.ImageAsync(id, slot, ct) is { } jpeg ? Results.File(jpeg, "image/jpeg") : Results.NotFound()).RequireAny(Permissions.ReportsView);
    }
}
