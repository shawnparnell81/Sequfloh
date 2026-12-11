using Microsoft.EntityFrameworkCore;

namespace Torqd.Api.Erp;

/// <summary>A NetSuite record as last read: items, vendors, customers and return authorizations. TORQD's own records are never
/// overwritten by a sync; these rows sit beside them and are linked by id or matched by number.</summary>
public class ErpRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();
    /// <summary>item, vendor, customer, rma.</summary>
    public string Kind { get; set; } = "";
    /// <summary>NetSuite internal id.</summary>
    public string ErpId { get; set; } = "";
    /// <summary>The number people use: item name / vendor entity id / customer entity id / RMA tran id.</summary>
    public string Number { get; set; } = "";
    public string NumberKey { get; set; } = "";
    public string? Name { get; set; }
    public bool IsInactive { get; set; }
    /// <summary>Everything NetSuite returned for the row, as JSON, for display.</summary>
    public string Data { get; set; } = "{}";
    /// <summary>The TORQD record this NetSuite record is linked to (part, supplier, customer or complaint), when linked.</summary>
    public Guid? LinkedId { get; set; }
    public DateTime? ErpModifiedAt { get; set; }
    public DateTime SyncedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>One sync or write-back attempt, kept for the sync log.</summary>
public class ErpSyncRun
{
    public Guid Id { get; set; } = Guid.NewGuid();
    /// <summary>pull or push.</summary>
    public string Direction { get; set; } = "pull";
    public string Kind { get; set; } = "";
    public DateTime StartedAt { get; set; } = DateTime.UtcNow;
    public DateTime? FinishedAt { get; set; }
    public int Read { get; set; }
    public int Added { get; set; }
    public int Updated { get; set; }
    public int Linked { get; set; }
    /// <summary>ok, failed, skipped.</summary>
    public string Outcome { get; set; } = "running";
    public string? Message { get; set; }
    public string? StartedByName { get; set; }
}

/// <summary>Something TORQD sends to NetSuite (a quality hold, an MRB disposition, a vendor credit). Queued, then sent; a failed
/// send stays in the queue with its error and is retried. The external id makes the send safe to repeat.</summary>
public class ErpOutbox
{
    public Guid Id { get; set; } = Guid.NewGuid();
    /// <summary>mrb-adjustment, vendor-credit.</summary>
    public string Kind { get; set; } = "";
    public string SourceType { get; set; } = "";
    public Guid SourceId { get; set; }
    /// <summary>The external id sent to NetSuite (TORQD-...). NetSuite upserts on it, so a retry never makes a second record.</summary>
    public string ExternalId { get; set; } = "";
    public string RecordType { get; set; } = "";
    public string Payload { get; set; } = "{}";
    /// <summary>queued, sent, failed.</summary>
    public string Status { get; set; } = "queued";
    public int Attempts { get; set; }
    public string? LastError { get; set; }
    public string? ErpId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string CreatedByName { get; set; } = "";
    public DateTime? SentAt { get; set; }
}

public static class ErpModel
{
    public static void Configure(ModelBuilder b)
    {
        b.Entity<ErpRecord>(e =>
        {
            e.ToTable("erp_records");
            e.Property(x => x.Kind).HasMaxLength(20);
            e.Property(x => x.ErpId).HasMaxLength(40);
            e.Property(x => x.Number).HasMaxLength(300);
            e.Property(x => x.NumberKey).HasMaxLength(300);
            e.Property(x => x.Name).HasMaxLength(500);
            e.HasIndex(x => new { x.Kind, x.ErpId }).IsUnique();
            e.HasIndex(x => new { x.Kind, x.NumberKey });
            e.HasIndex(x => x.LinkedId);
        });
        b.Entity<ErpSyncRun>(e =>
        {
            e.ToTable("erp_sync_runs");
            e.Property(x => x.Direction).HasMaxLength(10);
            e.Property(x => x.Kind).HasMaxLength(20);
            e.Property(x => x.Outcome).HasMaxLength(20);
            e.Property(x => x.Message).HasMaxLength(2000);
            e.Property(x => x.StartedByName).HasMaxLength(200);
            e.HasIndex(x => x.StartedAt);
        });
        b.Entity<ErpOutbox>(e =>
        {
            e.ToTable("erp_outbox");
            e.Property(x => x.Kind).HasMaxLength(40);
            e.Property(x => x.SourceType).HasMaxLength(40);
            e.Property(x => x.ExternalId).HasMaxLength(100);
            e.Property(x => x.RecordType).HasMaxLength(60);
            e.Property(x => x.Status).HasMaxLength(20);
            e.Property(x => x.LastError).HasMaxLength(2000);
            e.Property(x => x.ErpId).HasMaxLength(40);
            e.Property(x => x.CreatedByName).HasMaxLength(200);
            e.HasIndex(x => x.ExternalId).IsUnique();
            e.HasIndex(x => x.Status);
        });
        b.Entity<NetSuiteProfile>(e =>
        {
            e.ToTable("netsuite_profiles");
            e.HasKey(x => x.Profile);
            e.Property(x => x.Profile).HasMaxLength(20);
            e.Property(x => x.AccountId).HasMaxLength(40);
            e.Property(x => x.AuthMethod).HasMaxLength(10);
            e.Property(x => x.RestletScriptId).HasMaxLength(20);
            e.Property(x => x.RestletDeployId).HasMaxLength(20);
            e.Property(x => x.UpdatedByName).HasMaxLength(200);
        });
    }
}
