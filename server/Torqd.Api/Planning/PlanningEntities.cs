using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Torqd.Api.Domain;

namespace Torqd.Api.Planning;

/// <summary>An APQP project for one part: the five AIAG phases worked as gates. Numbers are APQP-year-xxxx.</summary>
public class ApqpProject
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Number { get; set; } = "";
    public string NumberKey { get; set; } = "";
    public string Title { get; set; } = "";
    public Guid? PartId { get; set; }
    public string? PartNumber { get; set; }
    public Guid? CustomerId { get; set; }
    public string? CustomerName { get; set; }
    public string? LeadName { get; set; }
    public DateOnly? TargetLaunch { get; set; }
    public string? Scope { get; set; }
    /// <summary>Plan and define, Product design, Process design, Validation, Launch and feedback, Completed, Cancelled.</summary>
    public string Phase { get; set; } = "Plan and define";
    public string? GateNotes { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string CreatedByName { get; set; } = "";
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public string? UpdatedByName { get; set; }
    /// <summary>The filled APQP workbook, once someone has saved the form in the app. Null until then; the download is built from the record.</summary>
    [JsonIgnore] public byte[]? Workbook { get; set; }
}

/// <summary>A PPAP submission. The level decides which of the 18 elements must be marked done before it can be submitted.</summary>
public class PpapSubmission
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Number { get; set; } = "";
    public string NumberKey { get; set; } = "";
    public Guid? PartId { get; set; }
    public string? PartNumber { get; set; }
    public string? PartRevision { get; set; }
    public Guid? ApqpProjectId { get; set; }
    public Guid? CustomerId { get; set; }
    public string? CustomerName { get; set; }
    /// <summary>1 to 5 (AIAG PPAP 4th edition).</summary>
    public int Level { get; set; } = 3;
    /// <summary>New part, Engineering change, Tooling change, Supplier change, Material change, Process change, Location change, Inactive tooling, Other.</summary>
    public string Reason { get; set; } = "New part";
    /// <summary>Comma separated element keys that are done (see PlanningRules.Elements).</summary>
    public string ElementsDone { get; set; } = "";
    /// <summary>Draft, Submitted, Approved, Interim approval, Rejected.</summary>
    public string Status { get; set; } = "Draft";
    public DateOnly? SubmittedOn { get; set; }
    public DateOnly? DecisionOn { get; set; }
    public string? CustomerComments { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string CreatedByName { get; set; } = "";
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public string? UpdatedByName { get; set; }
    /// <summary>The filled PPAP workbook, once someone has saved the form in the app.</summary>
    [JsonIgnore] public byte[]? Workbook { get; set; }
}

/// <summary>A process FMEA for one part. Released PFMEAs are locked; Revise returns one to Draft at the next revision.</summary>
public class Pfmea
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Number { get; set; } = "";
    public string NumberKey { get; set; } = "";
    public string Title { get; set; } = "";
    public Guid? PartId { get; set; }
    public string? PartNumber { get; set; }
    public string Revision { get; set; } = "A";
    public string? Team { get; set; }
    public DateOnly? NextReview { get; set; }
    /// <summary>Draft, In review, Released, Obsolete.</summary>
    public string Status { get; set; } = "Draft";
    public DateTime? ReleasedAt { get; set; }
    public string? ReleasedByName { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string CreatedByName { get; set; } = "";
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public string? UpdatedByName { get; set; }
    /// <summary>The filled PFMEA workbook, once someone has saved the form in the app.</summary>
    [JsonIgnore] public byte[]? Workbook { get; set; }
}

/// <summary>One PFMEA line: process step, failure mode, S/O/D, RPN and AIAG-VDA action priority.</summary>
public class PfmeaLine
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid PfmeaId { get; set; }
    public int Seq { get; set; }
    public string ProcessStep { get; set; } = "";
    public string? Function { get; set; }
    public string FailureMode { get; set; } = "";
    public string Effect { get; set; } = "";
    public int Severity { get; set; }
    /// <summary>none, SC (significant) or CC (critical). Severity 9-10 is always CC.</summary>
    public string Classification { get; set; } = "none";
    public string Cause { get; set; } = "";
    public string? PreventionControls { get; set; }
    public int Occurrence { get; set; }
    public string? DetectionControls { get; set; }
    public int Detection { get; set; }
    public int Rpn { get; set; }
    /// <summary>H, M or L.</summary>
    public string ActionPriority { get; set; } = "L";
    public string? RecommendedAction { get; set; }
    public string? Responsible { get; set; }
    public DateOnly? TargetDate { get; set; }
    public string? ActionTaken { get; set; }
}

/// <summary>A control plan for one part (prototype, pre-launch or production), optionally linked to its PFMEA.</summary>
public class ControlPlan
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Number { get; set; } = "";
    public string NumberKey { get; set; } = "";
    public string Title { get; set; } = "";
    public Guid? PartId { get; set; }
    public string? PartNumber { get; set; }
    public Guid? PfmeaId { get; set; }
    /// <summary>Prototype, Pre-launch, Production.</summary>
    public string Phase { get; set; } = "Production";
    public string Revision { get; set; } = "A";
    public string? KeyContact { get; set; }
    public string? ProcessFlowReference { get; set; }
    /// <summary>Draft, In review, Released, Obsolete.</summary>
    public string Status { get; set; } = "Draft";
    public DateTime? ReleasedAt { get; set; }
    public string? ReleasedByName { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string CreatedByName { get; set; } = "";
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public string? UpdatedByName { get; set; }
    /// <summary>The filled control plan workbook, once someone has saved the form in the app.</summary>
    [JsonIgnore] public byte[]? Workbook { get; set; }
}

/// <summary>One control plan characteristic: what is checked, how, how often, and the reaction plan.</summary>
public class ControlPlanLine
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ControlPlanId { get; set; }
    public int Seq { get; set; }
    public string OperationNo { get; set; } = "";
    public string ProcessStep { get; set; } = "";
    public string? MachineTooling { get; set; }
    public string Characteristic { get; set; } = "";
    /// <summary>Product or Process.</summary>
    public string CharacteristicType { get; set; } = "Product";
    /// <summary>none, SC or CC. Copied from the linked PFMEA line when that line is SC or CC.</summary>
    public string SpecialCharacteristic { get; set; } = "none";
    public string Specification { get; set; } = "";
    public decimal? Lsl { get; set; }
    public decimal? Usl { get; set; }
    public string MeasurementMethod { get; set; } = "";
    public string SampleSize { get; set; } = "";
    public string Frequency { get; set; } = "";
    public string? ControlMethod { get; set; }
    public string ReactionPlan { get; set; } = "";
    public string? Responsible { get; set; }
    public Guid? PfmeaLineId { get; set; }
}

public static class PlanningModel
{
    public static void Configure(ModelBuilder b)
    {
        static void Head<T>(Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<T> e) where T : class
        {
            e.Property("Number").HasMaxLength(20);
            e.Property("NumberKey").HasMaxLength(20);
            e.Property("PartNumber").HasMaxLength(200);
            e.HasIndex("NumberKey").IsUnique();
            e.HasOne<Part>().WithMany().HasForeignKey("PartId").OnDelete(DeleteBehavior.SetNull);
        }
        b.Entity<ApqpProject>(e =>
        {
            e.ToTable("apqp_projects"); Head(e);
            e.Property(x => x.Title).HasMaxLength(300);
            e.Property(x => x.CustomerName).HasMaxLength(200);
            e.Property(x => x.LeadName).HasMaxLength(200);
            e.Property(x => x.Phase).HasMaxLength(40);
            e.Property(x => x.Workbook).HasColumnType("bytea");
            e.HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.SetNull);
        });
        b.Entity<PpapSubmission>(e =>
        {
            e.ToTable("ppap_submissions"); Head(e);
            e.Property(x => x.PartRevision).HasMaxLength(40);
            e.Property(x => x.CustomerName).HasMaxLength(200);
            e.Property(x => x.Reason).HasMaxLength(40);
            e.Property(x => x.ElementsDone).HasMaxLength(1000);
            e.Property(x => x.Status).HasMaxLength(30);
            e.HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne<ApqpProject>().WithMany().HasForeignKey(x => x.ApqpProjectId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => x.PartId);
            e.Property(x => x.Workbook).HasColumnType("bytea");
        });
        b.Entity<Pfmea>(e =>
        {
            e.ToTable("pfmeas"); Head(e);
            e.Property(x => x.Title).HasMaxLength(300);
            e.Property(x => x.Revision).HasMaxLength(20);
            e.Property(x => x.Team).HasMaxLength(1000);
            e.Property(x => x.Status).HasMaxLength(20);
            e.Property(x => x.Workbook).HasColumnType("bytea");
        });
        b.Entity<PfmeaLine>(e =>
        {
            e.ToTable("pfmea_lines");
            e.Property(x => x.ProcessStep).HasMaxLength(300);
            e.Property(x => x.FailureMode).HasMaxLength(500);
            e.Property(x => x.Classification).HasMaxLength(10);
            e.Property(x => x.ActionPriority).HasMaxLength(2);
            e.Property(x => x.Responsible).HasMaxLength(200);
            e.HasIndex(x => x.PfmeaId);
            e.HasOne<Pfmea>().WithMany().HasForeignKey(x => x.PfmeaId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<ControlPlan>(e =>
        {
            e.ToTable("control_plans"); Head(e);
            e.Property(x => x.Title).HasMaxLength(300);
            e.Property(x => x.Phase).HasMaxLength(20);
            e.Property(x => x.Revision).HasMaxLength(20);
            e.Property(x => x.KeyContact).HasMaxLength(200);
            e.Property(x => x.ProcessFlowReference).HasMaxLength(200);
            e.Property(x => x.Status).HasMaxLength(20);
            e.Property(x => x.Workbook).HasColumnType("bytea");
            e.HasOne<Pfmea>().WithMany().HasForeignKey(x => x.PfmeaId).OnDelete(DeleteBehavior.SetNull);
        });
        b.Entity<ControlPlanLine>(e =>
        {
            e.ToTable("control_plan_lines");
            e.Property(x => x.OperationNo).HasMaxLength(40);
            e.Property(x => x.ProcessStep).HasMaxLength(300);
            e.Property(x => x.MachineTooling).HasMaxLength(300);
            e.Property(x => x.Characteristic).HasMaxLength(300);
            e.Property(x => x.CharacteristicType).HasMaxLength(20);
            e.Property(x => x.SpecialCharacteristic).HasMaxLength(10);
            e.Property(x => x.Specification).HasMaxLength(300);
            e.Property(x => x.MeasurementMethod).HasMaxLength(300);
            e.Property(x => x.SampleSize).HasMaxLength(60);
            e.Property(x => x.Frequency).HasMaxLength(100);
            e.Property(x => x.ControlMethod).HasMaxLength(300);
            e.Property(x => x.Responsible).HasMaxLength(200);
            e.Property(x => x.Lsl).HasPrecision(18, 6);
            e.Property(x => x.Usl).HasPrecision(18, 6);
            e.HasIndex(x => x.ControlPlanId);
            e.HasOne<ControlPlan>().WithMany().HasForeignKey(x => x.ControlPlanId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<PfmeaLine>().WithMany().HasForeignKey(x => x.PfmeaLineId).OnDelete(DeleteBehavior.SetNull);
        });
    }
}
