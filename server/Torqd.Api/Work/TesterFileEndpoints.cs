using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Endpoints;
using Torqd.Api.Files;
using Torqd.Api.Services;

namespace Torqd.Api.Work;

public record TestColumnsSave(string? ResultColumn, string? PassValues, string? ValueColumns, string? BatchColumn, string? DateColumn);

/// <summary>Tester result files on a work order (CSV, XLSX, PDF, TXT), read into tested, passed and failed like Sequfloh did.</summary>
public static class TesterFileEndpoints
{
    static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    public static object Dto(WorkOrderTestFile t) => new
    {
        t.Id, t.FileId, t.FileName, t.Batch, testDate = t.TestDate?.ToString("yyyy-MM-dd"), t.Tested, t.Passed, t.Failed,
        keyValues = JsonSerializer.Deserialize<List<TestKeyValue>>(t.KeyValues, Web) ?? [], t.UploadedByName, t.CreatedAt,
    };

    static string? Clean(string? s, int max) => string.IsNullOrWhiteSpace(s) ? null : s.Trim()[..Math.Min(s.Trim().Length, max)];
    static List<string>? Split(string? s) { var l = (s ?? "").Split([',', ';', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList(); return l.Count == 0 ? null : l; }

    public static void MapTesterFiles(this WebApplication app)
    {
        var g = app.MapGroup("/api/wo/{id:guid}");

        g.MapGet("/tester-files", async (Guid id, TorqdDb db) =>
        {
            var w = await db.WorkOrders.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (w is null) return Results.NotFound();
            var files = await db.WorkOrderTestFiles.AsNoTracking().Where(t => t.WorkOrderId == id).OrderBy(t => t.CreatedAt).ToListAsync();
            var map = TesterFiles.Map(w.TestColumns);
            return Results.Ok(new { files = files.Select(Dto), columns = new { map.ResultColumn, passValues = string.Join(", ", map.PassValues ?? []), valueColumns = string.Join(", ", map.ValueColumns ?? []), map.BatchColumn, map.DateColumn },
                defaultPassValues = TesterFiles.DefaultPassValues });
        }).RequireAny(Permissions.WoView);

        g.MapPost("/tester-files", async (Guid id, HttpRequest request, TorqdDb db, FileService files, CurrentUser current, AuditTrail audit, CancellationToken ct) =>
        {
            var w = await db.WorkOrders.FirstOrDefaultAsync(x => x.Id == id, ct);
            if (w is null) return Results.NotFound();
            if (!request.HasFormContentType) return Validate.Problem("Send the files as a form upload.");
            var form = await request.ReadFormAsync(ct);
            var batch = Clean(form["batch"], 100);
            DateOnly? testDate = DateOnly.TryParse(form["testDate"], out var td) ? td : null;
            var me = await FileEndpoints.ActorAsync(current);
            var map = TesterFiles.Map(w.TestColumns);
            var results = new List<object>(); var added = 0;
            foreach (var f in form.Files)
            {
                var name = Path.GetFileName(f.FileName);
                if (!TesterFiles.Allowed.Contains(Path.GetExtension(name).ToLowerInvariant())) { results.Add(new { name, outcome = "rejected", message = $"{name}: tester files must be CSV, XLSX, PDF or TXT." }); continue; }
                if (f.Length > TesterFiles.MaxFile) { results.Add(new { name, outcome = "rejected", message = $"{name} is larger than 25 MB." }); continue; }
                byte[] bytes;
                await using (var s = f.OpenReadStream()) { using var ms = new MemoryStream(); await s.CopyToAsync(ms, ct); bytes = ms.ToArray(); }
                TestRead read;
                try { read = TesterFiles.Parse(bytes, name, map); } catch (Exception) { read = new(null, null, null, [], null, null); } // an unreadable file is still kept
                var r = await files.AddToWorkOrderAsync(id, name, new MemoryStream(bytes), me, "Tester file", ct);
                if (r.File is null || r.Outcome != "created") { results.Add(new { name, outcome = r.Outcome, message = r.Message }); continue; }
                db.WorkOrderTestFiles.Add(new WorkOrderTestFile
                {
                    WorkOrderId = id, FileId = r.File.Id, FileName = name, Batch = batch ?? read.Batch, TestDate = testDate ?? read.TestDate,
                    Tested = read.Tested, Passed = read.Passed, Failed = read.Failed, KeyValues = JsonSerializer.Serialize(read.KeyValues, Web), UploadedByName = me.Name,
                });
                added++;
                results.Add(new { name, outcome = "created", tested = read.Tested, passed = read.Passed, failed = read.Failed, read = read.Tested is not null });
            }
            await db.SaveChangesAsync(ct);
            await audit.RecordAsync("create", "work-order", id.ToString(), $"Added {added} tester file(s) to {w.Number}");
            return Results.Ok(new { results });
        }).RequireAny(Permissions.WoWork);

        g.MapDelete("/tester-files/{tid:guid}", async (Guid id, Guid tid, TorqdDb db, FileService files, AuditTrail audit, CancellationToken ct) =>
        {
            var t = await db.WorkOrderTestFiles.FirstOrDefaultAsync(x => x.Id == tid && x.WorkOrderId == id, ct);
            if (t is null) return Results.NotFound();
            var f = await db.Files.FirstOrDefaultAsync(x => x.Id == t.FileId, ct);
            db.WorkOrderTestFiles.Remove(t);
            await db.SaveChangesAsync(ct);
            if (f is not null) await files.DeleteFileAsync(f, ct);
            await audit.RecordAsync("delete", "work-order", id.ToString(), $"Removed tester file {t.FileName}");
            return Results.NoContent();
        }).RequireAny(Permissions.WoEdit);

        // Remember how this order's tester files are read, and read them again with it.
        g.MapPut("/test-columns", async (Guid id, TestColumnsSave req, TorqdDb db, IFileStore store, AuditTrail audit, CancellationToken ct) =>
        {
            var w = await db.WorkOrders.FirstOrDefaultAsync(x => x.Id == id, ct);
            if (w is null) return Results.NotFound();
            var map = new TestColumnMap(Clean(req.ResultColumn, 200), Split(req.PassValues), Split(req.ValueColumns), Clean(req.BatchColumn, 200), Clean(req.DateColumn, 200));
            w.TestColumns = map.ResultColumn is null && map.PassValues is null && map.ValueColumns is null && map.BatchColumn is null && map.DateColumn is null
                ? null : JsonSerializer.Serialize(map, Web);
            foreach (var t in await db.WorkOrderTestFiles.Where(x => x.WorkOrderId == id).ToListAsync(ct))
            {
                var v = await db.FileVersions.Where(x => x.FileId == t.FileId).OrderByDescending(x => x.Number).FirstOrDefaultAsync(ct);
                if (v is null) continue;
                try
                {
                    await using var s = await store.OpenReadAsync(v.StorageKey, ct);
                    using var ms = new MemoryStream(); await s.CopyToAsync(ms, ct);
                    var read = TesterFiles.Parse(ms.ToArray(), t.FileName, map);
                    t.Tested = read.Tested; t.Passed = read.Passed; t.Failed = read.Failed; t.KeyValues = JsonSerializer.Serialize(read.KeyValues, Web);
                    t.Batch ??= read.Batch; t.TestDate ??= read.TestDate;
                }
                catch (Exception) { t.Tested = t.Passed = t.Failed = null; t.KeyValues = "[]"; }
            }
            await db.SaveChangesAsync(ct);
            await audit.RecordAsync("edit", "work-order", id.ToString(), $"Changed how tester files are read on {w.Number}");
            return Results.Ok(new { id });
        }).RequireAny(Permissions.WoWork);
    }
}
