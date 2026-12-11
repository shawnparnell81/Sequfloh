using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Torqd.Api.Data;
using Torqd.Api.Quality;

namespace Torqd.Api.Erp;

/// <summary>
/// Pulls NetSuite items, vendors, customers and return authorizations, and pushes queued write-backs.
/// Pulls are incremental on lastmodifieddate and never change TORQD's own records: a NetSuite item is matched to a part by
/// part number, a vendor to a supplier by code or name, a customer to a customer by name. A matched vendor fills the
/// supplier's NetSuite id; a new RMA (with no complaint yet) opens a complaint in Received so quality can triage it.
/// </summary>
public class NetSuiteSync(TorqdDb db, NetSuiteClient ns, IOptions<NetSuiteOptions> options, ILogger<NetSuiteSync> log)
{
    public static readonly string[] Kinds = ["item", "vendor", "customer", "rma"];

    /// <summary>SuiteQL for each kind. Standard NetSuite record and field names (Records Catalog); bound parameter = last sync.</summary>
    public static string QueryFor(string kind) => kind switch
    {
        "item" => "SELECT id, itemid, displayname, description, isinactive, itemtype, lastmodifieddate FROM item WHERE lastmodifieddate >= TO_DATE(?, 'YYYY-MM-DD HH24:MI:SS') ORDER BY id",
        "vendor" => "SELECT id, entityid, companyname, email, phone, isinactive, lastmodifieddate FROM vendor WHERE lastmodifieddate >= TO_DATE(?, 'YYYY-MM-DD HH24:MI:SS') ORDER BY id",
        "customer" => "SELECT id, entityid, companyname, email, isinactive, lastmodifieddate FROM customer WHERE lastmodifieddate >= TO_DATE(?, 'YYYY-MM-DD HH24:MI:SS') ORDER BY id",
        "rma" => "SELECT t.id, t.tranid, t.trandate, t.entity, BUILTIN.DF(t.entity) AS customername, t.memo, BUILTIN.DF(t.status) AS status, t.lastmodifieddate FROM transaction t WHERE t.type = 'RtnAuth' AND t.lastmodifieddate >= TO_DATE(?, 'YYYY-MM-DD HH24:MI:SS') ORDER BY t.id",
        _ => throw new ArgumentException("Unknown NetSuite record kind."),
    };

    public async Task<ErpSyncRun> PullAsync(string kind, string? startedBy, bool full, CancellationToken ct)
    {
        var run = new ErpSyncRun { Direction = "pull", Kind = kind, StartedByName = startedBy };
        db.ErpSyncRuns.Add(run);
        await db.SaveChangesAsync(ct);
        try
        {
            var since = full ? DateTime.UnixEpoch : await db.ErpSyncRuns.Where(r => r.Kind == kind && r.Direction == "pull" && r.Outcome == "ok")
                .OrderByDescending(r => r.StartedAt).Select(r => (DateTime?)r.StartedAt).FirstOrDefaultAsync(ct) ?? DateTime.UnixEpoch;
            // NetSuite compares in the account's time zone; go back a day so nothing on the boundary is missed. Upserts make repeats harmless.
            var from = (since == DateTime.UnixEpoch ? since : since.AddDays(-1)).ToString("yyyy-MM-dd HH:mm:ss");
            var rows = await ns.QueryAsync(QueryFor(kind), [from], ct: ct);
            run.Read = rows.Count;
            // Work in batches of 500: load what's already stored for the batch in one query, save once per batch.
            foreach (var batch in rows.Chunk(500))
            {
                var ids = batch.Select(r => S(r, "id")).Where(x => x != "").ToList();
                var known = await db.ErpRecords.Where(x => x.Kind == kind && ids.Contains(x.ErpId)).ToDictionaryAsync(x => x.ErpId, ct);
                Dictionary<string, Guid>? parts = null;
                if (kind == "item")
                {
                    var keys = batch.Select(r => S(r, "itemid").ToLowerInvariant()).Distinct().ToList();
                    parts = await db.Parts.Where(p => keys.Contains(p.PartKey)).GroupBy(p => p.PartKey).Select(g => new { g.Key, Id = g.First().Id }).ToDictionaryAsync(x => x.Key, x => x.Id, ct);
                }
                foreach (var row in batch) await ApplyAsync(kind, row, run, startedBy, known, parts, ct);
                await db.SaveChangesAsync(ct);
                db.ChangeTracker.Clear();
            }
            run = Reattach(run);
            run.Outcome = "ok";
        }
        catch (NetSuiteException e)
        {
            run = Reattach(run);
            run.Outcome = "failed"; run.Message = $"{e.Code}: {e.Message}";
            log.LogWarning("NetSuite {Kind} pull failed: {Message}", kind, e.Message);
        }
        run.FinishedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return run;
    }

    static string S(JsonObject r, string f) => r[f]?.ToString()?.Trim() ?? "";

    /// <summary>Batches clear the change tracker; put the run record back so its counts and outcome are saved.</summary>
    ErpSyncRun Reattach(ErpSyncRun run)
    {
        if (db.Entry(run).State == EntityState.Detached) db.ErpSyncRuns.Update(run);
        return run;
    }

    async Task ApplyAsync(string kind, JsonObject row, ErpSyncRun run, string? who, Dictionary<string, ErpRecord> known, Dictionary<string, Guid>? parts, CancellationToken ct)
    {
        var erpId = S(row, "id");
        if (erpId == "") return;
        var number = kind switch { "item" => S(row, "itemid"), "rma" => S(row, "tranid"), _ => S(row, "entityid") };
        var name = kind switch { "item" => S(row, "displayname") is { Length: > 0 } d ? d : S(row, "description"), "rma" => S(row, "customername"), _ => S(row, "companyname") };
        if (!known.TryGetValue(erpId, out var rec)) { rec = new ErpRecord { Kind = kind, ErpId = erpId }; db.ErpRecords.Add(rec); known[erpId] = rec; run.Added++; } else run.Updated++;
        rec.Number = number.Length > 300 ? number[..300] : number;
        rec.NumberKey = rec.Number.ToUpperInvariant();
        rec.Name = string.IsNullOrEmpty(name) ? null : name.Length > 500 ? name[..500] : name;
        rec.IsInactive = S(row, "isinactive") is "T" or "true";
        rec.Data = row.ToJsonString();
        rec.SyncedAt = DateTime.UtcNow;

        if (rec.LinkedId is null)
        {
            switch (kind)
            {
                case "item":
                    // Part Master keys are lower case.
                    if (parts!.TryGetValue(rec.Number.Trim().ToLowerInvariant(), out var partId)) rec.LinkedId = partId;
                    break;
                case "vendor":
                    var sup = await db.Suppliers.FirstOrDefaultAsync(s => s.ErpId == erpId, ct)
                        ?? await db.Suppliers.FirstOrDefaultAsync(s => s.ErpId == null && (s.CodeKey == rec.NumberKey || s.Name.ToUpper() == (rec.Name ?? "").ToUpper()), ct);
                    if (sup is not null) { sup.ErpId = erpId; sup.ErpSyncedAt = DateTime.UtcNow; rec.LinkedId = sup.Id; }
                    break;
                case "customer":
                    var key = (rec.Name ?? rec.Number).Trim().ToUpper();
                    rec.LinkedId = await db.Customers.Where(c => c.NameKey.ToUpper() == key).Select(c => (Guid?)c.Id).FirstOrDefaultAsync(ct);
                    break;
                case "rma":
                    var existing = await db.Complaints.FirstOrDefaultAsync(c => c.ErpReference == rec.Number, ct);
                    if (existing is null)
                    {
                        var custKey = (rec.Name ?? "").Trim().ToUpper();
                        var cust = await db.Customers.FirstOrDefaultAsync(c => c.NameKey.ToUpper() == custKey, ct);
                        var numbers = await db.Complaints.Select(c => c.NumberKey).ToListAsync(ct);
                        var c = new ComplaintRecord
                        {
                            Number = QmsRules.NextNumber("CC", QmsRules.LocalYear(), numbers), Title = $"NetSuite return {rec.Number}",
                            CustomerId = cust?.Id, CustomerName = cust?.Name ?? rec.Name ?? "NetSuite customer", CustomerReference = rec.Number,
                            Category = "Warranty claim", Description = S(row, "memo") is { Length: > 0 } m ? m : null, ErpReference = rec.Number,
                            ReceivedOn = DateOnly.TryParse(S(row, "trandate"), out var td) ? td : DateOnly.FromDateTime(DateTime.UtcNow),
                            CreatedByName = who ?? "NetSuite sync", UpdatedByName = who ?? "NetSuite sync",
                        };
                        c.NumberKey = c.Number.ToUpperInvariant();
                        QmsRules.NormalizeComplaint(c);
                        db.Complaints.Add(c);
                        await db.SaveChangesAsync(ct);
                        rec.LinkedId = c.Id;
                    }
                    else rec.LinkedId = existing.Id;
                    break;
            }
            if (rec.LinkedId is not null) run.Linked++;
        }
    }

    // ---- write-back ---------------------------------------------------------

    /// <summary>Queues an MRB disposition as a NetSuite inventory adjustment. Only scrap moves quantity; the account and
    /// location come from the NetSuite settings. Repeating it is safe: the external id is the disposition's id.</summary>
    public async Task<ErpOutbox> QueueMrbAsync(MrbDisposition d, string? partErpId, string who, CancellationToken ct)
    {
        var ext = $"TORQD-MRB-{d.Id:N}";
        var existing = await db.ErpOutbox.FirstOrDefaultAsync(x => x.ExternalId == ext, ct);
        if (existing is not null) return existing;
        var settings = options.Value;
        var ncr = await db.NcrRecords.AsNoTracking().FirstAsync(n => n.Id == d.NcrId, ct);
        var payload = new JsonObject
        {
            ["externalId"] = ext,
            ["memo"] = $"TORQD {ncr.Number}: MRB {d.Disposition} x {d.Quantity}. {d.Justification}",
            ["account"] = new JsonObject { ["id"] = settings.ScrapAccountId },
            ["subsidiary"] = string.IsNullOrWhiteSpace(settings.SubsidiaryId) ? null : new JsonObject { ["id"] = settings.SubsidiaryId },
            ["inventory"] = new JsonObject
            {
                ["items"] = new JsonArray(new JsonObject
                {
                    ["item"] = new JsonObject { ["id"] = partErpId },
                    ["location"] = new JsonObject { ["id"] = settings.LocationId },
                    ["adjustQtyBy"] = -d.Quantity,
                    ["memo"] = $"{ncr.Number} {d.Disposition}",
                }),
            },
        };
        if (payload["subsidiary"] is null) payload.Remove("subsidiary");
        var o = new ErpOutbox { Kind = "mrb-adjustment", SourceType = "mrb", SourceId = d.Id, ExternalId = ext, RecordType = "inventoryAdjustment", Payload = payload.ToJsonString(), CreatedByName = who };
        db.ErpOutbox.Add(o);
        await db.SaveChangesAsync(ct);
        return o;
    }

    /// <summary>Sends everything queued (or failed, up to 10 attempts). Upsert by external id, so a retry updates rather than duplicates.</summary>
    public async Task<ErpSyncRun> PushAsync(string? who, CancellationToken ct)
    {
        var run = new ErpSyncRun { Direction = "push", Kind = "outbox", StartedByName = who };
        db.ErpSyncRuns.Add(run);
        if (!options.Value.WriteBackEnabled)
        {
            run.Outcome = "skipped"; run.Message = "Write-back to NetSuite is turned off."; run.FinishedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
            return run;
        }
        var items = await db.ErpOutbox.Where(x => x.Status == "queued" || (x.Status == "failed" && x.Attempts < 10)).OrderBy(x => x.CreatedAt).Take(50).ToListAsync(ct);
        run.Read = items.Count;
        var failed = 0;
        foreach (var o in items)
        {
            o.Attempts++;
            try
            {
                o.ErpId = await ns.UpsertByExternalIdAsync(o.RecordType, o.ExternalId, JsonNode.Parse(o.Payload)!.AsObject(), ct);
                o.Status = "sent"; o.SentAt = DateTime.UtcNow; o.LastError = null;
                if (o.SourceType == "mrb")
                {
                    var d = await db.MrbDispositions.FirstOrDefaultAsync(x => x.Id == o.SourceId, ct);
                    if (d is not null) d.ErpReference = o.ErpId ?? o.ExternalId;
                }
                run.Updated++;
            }
            catch (NetSuiteException e) { o.Status = "failed"; o.LastError = $"{e.Code}: {e.Message}"; failed++; }
            await db.SaveChangesAsync(ct);
        }
        run.Outcome = failed == 0 ? "ok" : "failed";
        if (failed > 0) run.Message = $"{failed} of {items.Count} didn't send; they stay queued with their error.";
        run.FinishedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return run;
    }
}

/// <summary>Runs the pulls and pushes on a timer when NetSuite__SyncEnabled is true.</summary>
public class NetSuiteScheduler(IServiceScopeFactory scopes, IOptions<NetSuiteOptions> options, ILogger<NetSuiteScheduler> log) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        var o = options.Value;
        if (!o.SyncEnabled || !o.Configured) return;
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(Math.Clamp(o.SyncMinutes, 5, 1440)));
        while (await timer.WaitForNextTickAsync(stop))
        {
            try
            {
                using var scope = scopes.CreateScope();
                var sync = scope.ServiceProvider.GetRequiredService<NetSuiteSync>();
                foreach (var k in NetSuiteSync.Kinds) await sync.PullAsync(k, "NetSuite schedule", false, stop);
                await sync.PushAsync("NetSuite schedule", stop);
            }
            catch (OperationCanceledException) { break; }
            catch (Exception e) { log.LogWarning(e, "Scheduled NetSuite sync failed"); }
        }
    }
}
