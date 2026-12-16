using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Torqd.Api.Engineering;
using Microsoft.EntityFrameworkCore;
using Torqd.Api.Domain;
using Torqd.Api.Work;

namespace Torqd.Api.Data;

public class TorqdDb(DbContextOptions<TorqdDb> options) : DbContext(options), IDataProtectionKeyContext
{
    public DbSet<User> Users => Set<User>();
    public DbSet<UserPhoto> UserPhotos => Set<UserPhoto>();
    public DbSet<Role> Roles => Set<Role>();
    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();
    public DbSet<UserRole> UserRoles => Set<UserRole>();
    public DbSet<RoleTimeScope> RoleTimeScopes => Set<RoleTimeScope>();
    public DbSet<AppSetting> Settings => Set<AppSetting>();
    public DbSet<Sync.XDriveItem> XDriveItems => Set<Sync.XDriveItem>();
    public DbSet<Sync.XDriveRun> XDriveRuns => Set<Sync.XDriveRun>();
    public DbSet<DocumentEditApproval> DocumentEditApprovals => Set<DocumentEditApproval>();
    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();
    public DbSet<Folder> Folders => Set<Folder>();
    public DbSet<StoredFile> Files => Set<StoredFile>();
    public DbSet<WorkOrderType> WorkOrderTypes => Set<WorkOrderType>();
    public DbSet<WorkOrder> WorkOrders => Set<WorkOrder>();
    public DbSet<FaiPart> FaiParts => Set<FaiPart>();
    public DbSet<WorkOrderIssuedNumber> WorkOrderIssuedNumbers => Set<WorkOrderIssuedNumber>();
    public DbSet<WorkOrderCrew> WorkOrderCrew => Set<WorkOrderCrew>();
    public DbSet<WorkOrderTemplate> WorkOrderTemplates => Set<WorkOrderTemplate>();
    public DbSet<WorkOrderPart> WorkOrderParts => Set<WorkOrderPart>();
    public DbSet<WorkOrderTestFile> WorkOrderTestFiles => Set<WorkOrderTestFile>();
    public DbSet<WorkOrderDrawingLink> WorkOrderDrawingLinks => Set<WorkOrderDrawingLink>();
    public DbSet<TimeEntry> TimeEntries => Set<TimeEntry>();
    public DbSet<InspectionRequest> InspectionRequests => Set<InspectionRequest>();
    public DbSet<InspectionReportLine> InspectionReportLines => Set<InspectionReportLine>();
    public DbSet<Site> Sites => Set<Site>();
    public DbSet<RepairProfile> RepairProfiles => Set<RepairProfile>();
    public DbSet<RepairProfilePart> RepairProfileParts => Set<RepairProfilePart>();
    public DbSet<NcrRecord> NcrRecords => Set<NcrRecord>();
    public DbSet<Quality.CapaRecord> CapaRecords => Set<Quality.CapaRecord>();
    public DbSet<Quality.CapaAction> CapaActions => Set<Quality.CapaAction>();
    public DbSet<Quality.ComplaintRecord> Complaints => Set<Quality.ComplaintRecord>();
    public DbSet<Quality.Supplier> Suppliers => Set<Quality.Supplier>();
    public DbSet<Quality.SupplierScorecard> SupplierScorecards => Set<Quality.SupplierScorecard>();
    public DbSet<Quality.ScarRecord> Scars => Set<Quality.ScarRecord>();
    public DbSet<Quality.MrbDisposition> MrbDispositions => Set<Quality.MrbDisposition>();
    public DbSet<Erp.ErpRecord> ErpRecords => Set<Erp.ErpRecord>();
    public DbSet<Erp.ErpSyncRun> ErpSyncRuns => Set<Erp.ErpSyncRun>();
    public DbSet<Erp.ErpOutbox> ErpOutbox => Set<Erp.ErpOutbox>();
    public DbSet<Erp.NetSuiteProfile> NetSuiteProfiles => Set<Erp.NetSuiteProfile>();
    public DbSet<DevelopmentPacket> DevelopmentPackets => Set<DevelopmentPacket>();
    public DbSet<DevelopmentNote> DevelopmentNotes => Set<DevelopmentNote>();
    public DbSet<DevelopmentDrawing> DevelopmentDrawings => Set<DevelopmentDrawing>();
    public DbSet<DevelopmentLink> DevelopmentLinks => Set<DevelopmentLink>();
    public DbSet<DayClockEntry> DayClock => Set<DayClockEntry>();
    public DbSet<TimeCorrection> TimeCorrections => Set<TimeCorrection>();
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<ProjectCost> ProjectCosts => Set<ProjectCost>();
    public DbSet<CrewSession> CrewSessions => Set<CrewSession>();
    public DbSet<ChargebackReport> Chargebacks => Set<ChargebackReport>();
    public DbSet<ChargebackLink> ChargebackLinks => Set<ChargebackLink>();
    public DbSet<ChargebackPart> ChargebackParts => Set<ChargebackPart>();
    public DbSet<ChargebackCost> ChargebackCosts => Set<ChargebackCost>();
    public DbSet<SavedReport> SavedReports => Set<SavedReport>();
    public DbSet<Conversation> Conversations => Set<Conversation>();
    public DbSet<ConversationMember> ConversationMembers => Set<ConversationMember>();
    public DbSet<Message> Messages => Set<Message>();
    public DbSet<MessageAttachment> MessageAttachments => Set<MessageAttachment>();
    public DbSet<MessageReaction> MessageReactions => Set<MessageReaction>();
    public DbSet<FormTemplate> FormTemplates => Set<FormTemplate>();
    public DbSet<FormAssignment> FormAssignments => Set<FormAssignment>();
    public DbSet<FilledForm> FilledForms => Set<FilledForm>();
    public DbSet<Forms.Built.FormDesign> FormDesigns => Set<Forms.Built.FormDesign>();
    public DbSet<Forms.Built.FormDesignVersion> FormDesignVersions => Set<Forms.Built.FormDesignVersion>();
    public DbSet<Forms.Built.FormEntry> FormEntries => Set<Forms.Built.FormEntry>();
    public DbSet<Forms.Built.FormEntrySignature> FormEntrySignatures => Set<Forms.Built.FormEntrySignature>();
    public DbSet<Forms.Built.FormEntryEvent> FormEntryEvents => Set<Forms.Built.FormEntryEvent>();
    public DbSet<FileVersion> FileVersions => Set<FileVersion>();
    public DbSet<ProductLine> ProductLines => Set<ProductLine>();
    public DbSet<Part> Parts => Set<Part>();
    public DbSet<Drawing> Drawings => Set<Drawing>();
    public DbSet<DrawingRevision> DrawingRevisions => Set<DrawingRevision>();
    public DbSet<PartDrawingLink> PartDrawingLinks => Set<PartDrawingLink>();
    public DbSet<PartCustomer> PartCustomers => Set<PartCustomer>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Brand> Brands => Set<Brand>();
    public DbSet<Reports.Quality.MonthlyQualityReport> MonthlyQualityReports => Set<Reports.Quality.MonthlyQualityReport>();
    public DbSet<Reports.Quality.MonthlyReportFile> MonthlyReportFiles => Set<Reports.Quality.MonthlyReportFile>();
    public DbSet<PartBrand> PartBrands => Set<PartBrand>();
    public DbSet<PartAssembly> PartAssemblies => Set<PartAssembly>();
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();
    public DbSet<Markup> Markups => Set<Markup>();
    public DbSet<WorkInstruction> WorkInstructions => Set<WorkInstruction>();
    public DbSet<WorkInstructionRevision> WorkInstructionRevisions => Set<WorkInstructionRevision>();
    public DbSet<WorkInstructionFolder> WorkInstructionFolders => Set<WorkInstructionFolder>();
    public DbSet<DrawingFolder> DrawingFolders => Set<DrawingFolder>();
    public DbSet<ShareLink> ShareLinks => Set<ShareLink>();
    public DbSet<UserInvite> UserInvites => Set<UserInvite>();
    public DbSet<ReportSchedule> ReportSchedules => Set<ReportSchedule>();
    public DbSet<ReportRun> ReportRuns => Set<ReportRun>();
    public DbSet<Endpoints.DropdownList> DropdownLists => Set<Endpoints.DropdownList>();
    public DbSet<Endpoints.DropdownValue> DropdownValues => Set<Endpoints.DropdownValue>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        Sync.XDriveModel.Configure(b);
        Quality.QmsModel.Configure(b);
        Erp.ErpModel.Configure(b);
        Planning.PlanningModel.Configure(b);
        b.Entity<Endpoints.DropdownList>(e =>
        {
            e.ToTable("dropdown_lists");
            e.Property(x => x.Key).HasMaxLength(120);
            e.Property(x => x.Name).HasMaxLength(120);
            e.Property(x => x.Description).HasMaxLength(500);
            e.HasIndex(x => x.Key).IsUnique();
            e.HasMany(x => x.Values).WithOne().HasForeignKey(v => v.ListId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<Endpoints.DropdownValue>(e =>
        {
            e.ToTable("dropdown_values");
            e.Property(x => x.Label).HasMaxLength(200);
            e.HasIndex(x => new { x.ListId, x.Seq });
        });
        b.Entity<DrawingFolder>(e =>
        {
            e.ToTable("drawing_folders");
            e.Property(x => x.Name).HasMaxLength(200);
            e.Property(x => x.NameKey).HasMaxLength(200);
            // Same name is allowed in different folders, but not twice inside one folder (case-insensitive, like Windows).
            e.HasIndex(x => new { x.ParentId, x.NameKey }).IsUnique().AreNullsDistinct(false);
            e.HasOne<DrawingFolder>().WithMany().HasForeignKey(x => x.ParentId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany<Drawing>().WithOne().HasForeignKey(d => d.FolderId).OnDelete(DeleteBehavior.SetNull);
        });
        b.Entity<ShareLink>(e =>
        {
            e.ToTable("share_links");
            e.Property(x => x.Kind).HasMaxLength(20);
            e.Property(x => x.TokenHash).HasMaxLength(64);
            e.Property(x => x.Note).HasMaxLength(300);
            e.HasIndex(x => x.TokenHash).IsUnique();
            e.HasIndex(x => new { x.Kind, x.TargetId });
        });
        b.Entity<UserInvite>(e =>
        {
            e.ToTable("user_invites");
            e.Property(x => x.Email).HasMaxLength(256);
            e.Property(x => x.DisplayName).HasMaxLength(120);
            e.Property(x => x.TokenHash).HasMaxLength(64);
            e.HasIndex(x => x.TokenHash).IsUnique();
        });
        b.Entity<ReportSchedule>(e =>
        {
            e.ToTable("report_schedules");
            e.HasIndex(x => x.ReportId).IsUnique();
            e.Property(x => x.Frequency).HasMaxLength(20);
            e.Property(x => x.Period).HasMaxLength(20);
            e.Property(x => x.Format).HasMaxLength(10);
            e.HasOne<SavedReport>().WithMany().HasForeignKey(x => x.ReportId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<ReportRun>(e =>
        {
            e.ToTable("report_runs");
            e.HasIndex(x => new { x.ReportId, x.RanAt });
            e.HasOne<SavedReport>().WithMany().HasForeignKey(x => x.ReportId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<User>(e =>
        {
            e.ToTable("users");
            e.HasIndex(x => x.Email).IsUnique();
            e.Property(x => x.Email).HasMaxLength(256);
            e.Property(x => x.DisplayName).HasMaxLength(120);
            e.Property(x => x.Presence).HasMaxLength(20);
        });
        b.Entity<UserPhoto>(e =>
        {
            e.ToTable("user_photos");
            e.HasKey(x => x.UserId);
            e.Property(x => x.ContentType).HasMaxLength(40);
            e.HasOne<User>().WithOne().HasForeignKey<UserPhoto>(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<Role>(e =>
        {
            e.ToTable("roles");
            e.HasIndex(x => x.Name).IsUnique();
            e.Property(x => x.Name).HasMaxLength(80);
            e.Property(x => x.Description).HasMaxLength(400);
        });
        b.Entity<RolePermission>(e =>
        {
            e.ToTable("role_permissions");
            e.HasKey(x => new { x.RoleId, x.Permission });
            e.Property(x => x.Permission).HasMaxLength(80);
            e.HasOne<Role>().WithMany(r => r.Permissions).HasForeignKey(x => x.RoleId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<UserRole>(e =>
        {
            e.ToTable("user_roles");
            e.HasKey(x => new { x.UserId, x.RoleId });
            e.HasOne(x => x.User).WithMany(u => u.Roles).HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Role).WithMany(r => r.Users).HasForeignKey(x => x.RoleId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<RoleTimeScope>(e =>
        {
            e.ToTable("role_time_scopes");
            e.HasKey(x => new { x.RoleId, x.TargetRoleId });
            e.HasOne(x => x.Role).WithMany(r => r.TimeScopes).HasForeignKey(x => x.RoleId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.TargetRole).WithMany().HasForeignKey(x => x.TargetRoleId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<AppSetting>(e =>
        {
            e.ToTable("settings");
            e.HasKey(x => x.Key);
            e.Property(x => x.Key).HasMaxLength(80);
        });

        b.Entity<DocumentEditApproval>(e =>
        {
            e.ToTable("document_edit_approvals");
            e.HasIndex(x => new { x.SubjectType, x.SubjectId, x.Version });
            e.Property(x => x.Area).HasMaxLength(80);
            e.Property(x => x.SubjectType).HasMaxLength(40);
            e.Property(x => x.Status).HasMaxLength(20);
            e.Property(x => x.SavedByName).HasMaxLength(200);
            e.Property(x => x.ApprovedByName).HasMaxLength(200);
        });
        b.Entity<AuditEntry>(e =>
        {
            e.ToTable("audit_entries");
            e.HasIndex(x => x.At);
            e.Property(x => x.Action).HasMaxLength(40);
            e.Property(x => x.EntityType).HasMaxLength(40);
            e.Property(x => x.EntityId).HasMaxLength(80);
            e.Property(x => x.Summary).HasMaxLength(600);
            e.Property(x => x.ParentType).HasMaxLength(40);
            e.Property(x => x.ParentId).HasMaxLength(80);
            e.HasIndex(x => new { x.EntityType, x.EntityId });
            e.HasIndex(x => new { x.ParentType, x.ParentId });
        });
        b.Entity<Folder>(e =>
        {
            e.ToTable("folders");
            e.Property(x => x.Name).HasMaxLength(255);
            e.Property(x => x.NameKey).HasMaxLength(255);
            e.HasIndex(x => new { x.ParentId, x.NameKey }).IsUnique().AreNullsDistinct(false);
            e.HasOne<Folder>().WithMany().HasForeignKey(x => x.ParentId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<StoredFile>(e =>
        {
            e.ToTable("files");
            e.Property(x => x.Name).HasMaxLength(255);
            e.Property(x => x.NameKey).HasMaxLength(255);
            e.Property(x => x.ContentType).HasMaxLength(160);
            e.Property(x => x.Scope).HasMaxLength(10).HasDefaultValue(FileScope.Files);
            e.HasIndex(x => new { x.Scope, x.FolderId, x.OwnerId, x.NameKey }).IsUnique().AreNullsDistinct(false);
            e.HasOne<Folder>().WithMany().HasForeignKey(x => x.FolderId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<WorkOrder>().WithMany().HasForeignKey(x => x.WorkOrderId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Versions).WithOne().HasForeignKey(v => v.FileId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<FileVersion>(e =>
        {
            e.ToTable("file_versions");
            e.HasIndex(x => new { x.FileId, x.Number }).IsUnique();
            e.Property(x => x.StorageKey).HasMaxLength(80);
            e.Property(x => x.ContentType).HasMaxLength(160);
            e.Property(x => x.Sha256).HasMaxLength(64);
            e.Property(x => x.Note).HasMaxLength(400);
        });

        b.Entity<WorkOrderType>(e =>
        {
            e.ToTable("work_order_types");
            e.Property(x => x.Name).HasMaxLength(80);
            e.Property(x => x.NameKey).HasMaxLength(80);
            e.Property(x => x.Prefix).HasMaxLength(20);
            e.Property(x => x.PrefixKey).HasMaxLength(20);
            e.Property(x => x.Kind).HasMaxLength(20);
            e.Property(x => x.Color).HasMaxLength(20);
            e.HasIndex(x => x.NameKey).IsUnique();
            e.HasIndex(x => x.PrefixKey).IsUnique();
        });
        b.Entity<WorkOrder>(e =>
        {
            e.ToTable("work_orders");
            e.Property(x => x.Number).HasMaxLength(200);
            e.Property(x => x.NumberKey).HasMaxLength(200);
            e.Property(x => x.Title).HasMaxLength(300);
            e.Property(x => x.Status).HasMaxLength(20);
            e.Property(x => x.Customer).HasMaxLength(200);
            e.Property(x => x.Notes).HasMaxLength(4000);
            e.Property(x => x.Priority).HasMaxLength(50).HasDefaultValue("Normal");
            e.Property(x => x.Findings).HasMaxLength(4000);
            e.Property(x => x.WorkCompleted).HasMaxLength(4000);
            e.Property(x => x.DiscoveredBy).HasMaxLength(200);
            e.Property(x => x.PurchaseOrder).HasMaxLength(100);
            e.Property(x => x.WarrantyClaim).HasMaxLength(100);
            e.Property(x => x.RecallNumber).HasMaxLength(100);
            e.Property(x => x.RepairMethod).HasMaxLength(1000);
            e.Property(x => x.TestColumns).HasMaxLength(2000);
            e.Property(x => x.PartNumber).HasMaxLength(100);
            e.Property(x => x.PartDescription).HasMaxLength(500);
            e.Property(x => x.DrawingNumber).HasMaxLength(100);
            e.Property(x => x.DrawingRevision).HasMaxLength(20);
            e.Property(x => x.SignOffNote).HasMaxLength(1000);
            e.Property(x => x.HoldReason).HasMaxLength(500);
            e.Property(x => x.CloseNote).HasMaxLength(1000);
            e.Property(x => x.CancelReason).HasMaxLength(500);
            e.HasIndex(x => x.NumberKey).IsUnique();
            e.HasIndex(x => x.Status);
            e.HasIndex(x => x.CreatedAt);
            e.HasOne<WorkOrderType>().WithMany().HasForeignKey(x => x.TypeId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Part>().WithMany().HasForeignKey(x => x.PartId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne<ProductLine>().WithMany().HasForeignKey(x => x.ProductLineId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne<Drawing>().WithMany().HasForeignKey(x => x.DrawingId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne<DrawingRevision>().WithMany().HasForeignKey(x => x.DrawingRevisionId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne<WorkInstruction>().WithMany().HasForeignKey(x => x.WorkInstructionId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne<FormTemplate>().WithMany().HasForeignKey(x => x.ValidationFormId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => x.ProjectId);
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => x.SiteId);
            e.HasOne<Site>().WithMany().HasForeignKey(x => x.SiteId).OnDelete(DeleteBehavior.SetNull);
        });
        b.Entity<FaiPart>(e =>
        {
            e.ToTable("fai_parts");
            e.Property(x => x.PartNumber).HasMaxLength(200);
            e.Property(x => x.ProductLine).HasMaxLength(300);
            e.Property(x => x.Status).HasMaxLength(40);
            e.HasIndex(x => x.PartNumber);
            e.HasIndex(x => x.WorkOrderId);
            e.HasOne<WorkOrder>().WithMany().HasForeignKey(x => x.WorkOrderId).OnDelete(DeleteBehavior.SetNull);
        });
        b.Entity<WorkOrderIssuedNumber>(e =>
        {
            e.ToTable("work_order_issued_numbers");
            e.Property(x => x.Number).HasMaxLength(200);
            e.Property(x => x.NumberKey).HasMaxLength(200);
            e.HasIndex(x => x.NumberKey).IsUnique();
        });
        b.Entity<WorkOrderCrew>(e =>
        {
            e.ToTable("work_order_crew");
            e.HasKey(x => new { x.WorkOrderId, x.UserId });
            e.Property(x => x.UserName).HasMaxLength(200);
            e.Property(x => x.How).HasMaxLength(20);
            e.HasOne<WorkOrder>().WithMany().HasForeignKey(x => x.WorkOrderId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<WorkOrderTemplate>(e =>
        {
            e.ToTable("work_order_templates");
            e.Property(x => x.Name).HasMaxLength(120);
            e.Property(x => x.NameKey).HasMaxLength(120);
            e.Property(x => x.Title).HasMaxLength(300);
            e.Property(x => x.PartNumber).HasMaxLength(100);
            e.Property(x => x.Customer).HasMaxLength(200);
            e.Property(x => x.Priority).HasMaxLength(50);
            e.Property(x => x.CreatedByName).HasMaxLength(200);
            e.HasIndex(x => x.NameKey).IsUnique();
            e.HasOne<WorkOrderType>().WithMany().HasForeignKey(x => x.TypeId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Part>().WithMany().HasForeignKey(x => x.PartId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne<WorkInstruction>().WithMany().HasForeignKey(x => x.WorkInstructionId).OnDelete(DeleteBehavior.SetNull);
        });
        b.Entity<WorkOrderPart>(e =>
        {
            e.ToTable("work_order_parts");
            e.Property(x => x.PartNumber).HasMaxLength(100);
            e.Property(x => x.Description).HasMaxLength(500);
            e.Property(x => x.Notes).HasMaxLength(1000);
            e.Property(x => x.Quantity).HasPrecision(12, 3);
            e.HasIndex(x => new { x.WorkOrderId, x.Seq });
            e.HasOne<WorkOrder>().WithMany().HasForeignKey(x => x.WorkOrderId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<WorkOrderTestFile>(e =>
        {
            e.ToTable("work_order_test_files");
            e.Property(x => x.FileName).HasMaxLength(300);
            e.Property(x => x.Batch).HasMaxLength(100);
            e.Property(x => x.UploadedByName).HasMaxLength(200);
            e.HasIndex(x => x.WorkOrderId);
            e.HasIndex(x => x.FileId);
            e.HasOne<WorkOrder>().WithMany().HasForeignKey(x => x.WorkOrderId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<WorkOrderDrawingLink>(e =>
        {
            e.ToTable("work_order_drawing_links");
            e.HasKey(x => new { x.WorkOrderId, x.DrawingId });
            e.Property(x => x.LinkedByName).HasMaxLength(200);
            e.Property(x => x.Method).HasMaxLength(20);
            e.HasIndex(x => x.DrawingId);
            e.HasOne<WorkOrder>().WithMany().HasForeignKey(x => x.WorkOrderId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Drawing>().WithMany().HasForeignKey(x => x.DrawingId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<DrawingRevision>().WithMany().HasForeignKey(x => x.DrawingRevisionId).OnDelete(DeleteBehavior.SetNull);
        });
        b.Entity<InspectionRequest>(e =>
        {
            e.ToTable("inspection_requests");
            e.Property(x => x.Number).HasMaxLength(200);
            e.Property(x => x.NumberKey).HasMaxLength(200);
            e.Property(x => x.PartNumber).HasMaxLength(200);
            e.Property(x => x.Reason).HasMaxLength(300);
            e.Property(x => x.Requirement).HasMaxLength(2000);
            e.Property(x => x.Priority).HasMaxLength(50);
            e.Property(x => x.Status).HasMaxLength(20);
            e.Property(x => x.InspectionType).HasMaxLength(120);
            e.Property(x => x.Lot).HasMaxLength(200);
            e.Property(x => x.InspectionResult).HasMaxLength(80);
            e.HasIndex(x => x.NumberKey).IsUnique();
            e.HasIndex(x => x.SiteId);
            e.HasOne<Site>().WithMany().HasForeignKey(x => x.SiteId).OnDelete(DeleteBehavior.SetNull);
        });
        b.Entity<DayClockEntry>(e =>
        {
            e.ToTable("day_clock");
            e.Property(x => x.UserName).HasMaxLength(200);
            e.HasIndex(x => new { x.UserId, x.InAt });
        });
        b.Entity<TimeEntry>(e =>
        {
            e.ToTable("time_entries");
            e.Property(x => x.UserName).HasMaxLength(200);
            e.Property(x => x.Activity).HasMaxLength(200);
            e.Property(x => x.Note).HasMaxLength(1000);
            e.Property(x => x.Source).HasMaxLength(20);
            e.HasIndex(x => new { x.UserId, x.StartedAt });
            e.HasIndex(x => x.WorkOrderId);
            // One running clock per person.
            e.HasIndex(x => x.UserId).IsUnique().HasFilter("\"EndedAt\" IS NULL").HasDatabaseName("IX_time_entries_running");
            e.HasOne<WorkOrder>().WithMany().HasForeignKey(x => x.WorkOrderId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.ProjectId);
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<TimeCorrection>(e =>
        {
            e.ToTable("time_corrections");
            e.Property(x => x.UserName).HasMaxLength(200);
            e.Property(x => x.Reason).HasMaxLength(1000);
            e.Property(x => x.Status).HasMaxLength(20);
            e.Property(x => x.DecisionNote).HasMaxLength(1000);
            e.HasIndex(x => x.Status);
            e.HasOne<TimeEntry>().WithMany().HasForeignKey(x => x.TimeEntryId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Project>(e =>
        {
            e.ToTable("projects");
            e.Property(x => x.Name).HasMaxLength(200);
            e.Property(x => x.NameKey).HasMaxLength(200);
            e.Property(x => x.Reference).HasMaxLength(100);
            e.Property(x => x.Customer).HasMaxLength(200);
            e.Property(x => x.Description).HasMaxLength(2000);
            e.Property(x => x.Notes).HasMaxLength(4000);
            e.Property(x => x.Status).HasMaxLength(20);
            e.Property(x => x.CancelReason).HasMaxLength(500);
            e.HasIndex(x => x.NameKey).IsUnique();
            e.HasIndex(x => x.Status);
        });
        b.Entity<ProjectCost>(e =>
        {
            e.ToTable("project_costs");
            e.Property(x => x.Description).HasMaxLength(300);
            e.Property(x => x.Note).HasMaxLength(1000);
            e.Property(x => x.Amount).HasPrecision(14, 2);
            e.HasIndex(x => new { x.ProjectId, x.Seq });
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<CrewSession>(e =>
        {
            e.ToTable("crew_sessions");
            e.Property(x => x.Lead).HasMaxLength(200);
            e.Property(x => x.Note).HasMaxLength(1000);
            e.HasIndex(x => x.WorkOrderId);
            e.HasIndex(x => x.ProjectId);
            e.HasOne<WorkOrder>().WithMany().HasForeignKey(x => x.WorkOrderId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<ChargebackReport>(e =>
        {
            e.ToTable("chargebacks");
            e.Property(x => x.Title).HasMaxLength(300);
            e.Property(x => x.Scope).HasMaxLength(20);
            e.Property(x => x.PeriodLabel).HasMaxLength(100);
            foreach (var p in new[] { "Supplier", "SupplierReference", "WorkOrderNumber", "PartNumber", "SupplierPartNumber", "DiscoveryMethod", "Result" })
                e.Property(p).HasMaxLength(300);
            foreach (var p in new[] { "PartDescription", "LotCodes" }) e.Property(p).HasMaxLength(1000);
            foreach (var p in new[] { "TaskDescription", "RootCause", "CorrectiveAction", "Notes" }) e.Property(p).HasMaxLength(8000);
            e.Property(x => x.Sections).HasMaxLength(1000);
            e.Property(x => x.HourlyRate).HasPrecision(12, 2);
            foreach (var p in new[] { "CrewHours", "PeopleHours", "TotalHours" }) e.Property(p).HasPrecision(14, 2);
            foreach (var p in new[] { "LaborCost", "PartsCost", "OtherCost", "Total" }) e.Property(p).HasPrecision(14, 2);
            e.Property(x => x.TimeFingerprint).HasMaxLength(64);
            e.Property(x => x.Status).HasMaxLength(20);
            e.Property(x => x.CancelReason).HasMaxLength(500);
            e.HasIndex(x => x.Seq).IsUnique();
            e.HasIndex(x => x.ProjectId);
            e.HasOne<Project>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<SavedReport>(e =>
        {
            e.ToTable("reports");
            e.Property(x => x.Kind).HasMaxLength(20);
            e.Property(x => x.Title).HasMaxLength(300);
            e.Property(x => x.PeriodLabel).HasMaxLength(100);
            e.Property(x => x.TimeZone).HasMaxLength(100);
            e.Property(x => x.FilterStatus).HasMaxLength(20);
            e.Property(x => x.Notes).HasMaxLength(8000);
            e.Property(x => x.Sections).HasMaxLength(1000);
            e.Property(x => x.Status).HasMaxLength(20);
            e.Property(x => x.CancelReason).HasMaxLength(500);
            e.HasIndex(x => new { x.Kind, x.Seq }).IsUnique();
        });
        b.Entity<Conversation>(e =>
        {
            e.ToTable("conversations");
            e.Property(x => x.Kind).HasMaxLength(20);
            e.Property(x => x.Name).HasMaxLength(120);
            e.Property(x => x.DirectKey).HasMaxLength(80);
            e.HasIndex(x => x.DirectKey).IsUnique();
            e.HasIndex(x => x.WorkOrderId).IsUnique();
            e.HasIndex(x => x.ProductLineId).IsUnique();
            e.HasOne<WorkOrder>().WithMany().HasForeignKey(x => x.WorkOrderId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne<ProductLine>().WithMany().HasForeignKey(x => x.ProductLineId).OnDelete(DeleteBehavior.SetNull);
        });
        b.Entity<ConversationMember>(e =>
        {
            e.ToTable("conversation_members");
            e.HasKey(x => new { x.ConversationId, x.UserId });
            e.HasIndex(x => x.UserId);
            e.HasOne<Conversation>().WithMany().HasForeignKey(x => x.ConversationId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<Message>(e =>
        {
            e.ToTable("messages");
            e.Property(x => x.Kind).HasMaxLength(20);
            e.Property(x => x.SenderName).HasMaxLength(200);
            e.Property(x => x.Body).HasMaxLength(4000);
            e.Property(x => x.PinnedByName).HasMaxLength(200);
            e.HasIndex(x => new { x.ConversationId, x.CreatedAt });
            e.HasOne<Conversation>().WithMany().HasForeignKey(x => x.ConversationId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<MessageAttachment>(e =>
        {
            e.ToTable("message_attachments");
            e.Property(x => x.Name).HasMaxLength(255);
            e.HasIndex(x => x.MessageId);
            e.HasIndex(x => x.FileId);
            e.HasOne<Message>().WithMany().HasForeignKey(x => x.MessageId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<StoredFile>().WithMany().HasForeignKey(x => x.FileId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<MessageReaction>(e =>
        {
            e.ToTable("message_reactions");
            e.HasKey(x => new { x.MessageId, x.UserId, x.Emoji });
            e.Property(x => x.Emoji).HasMaxLength(16);
            e.Property(x => x.UserName).HasMaxLength(200);
            e.HasOne<Message>().WithMany().HasForeignKey(x => x.MessageId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<ChargebackLink>(e =>
        {
            e.ToTable("chargeback_links");
            e.HasKey(x => new { x.ReportId, x.WorkOrderId });
            e.HasOne<ChargebackReport>().WithMany().HasForeignKey(x => x.ReportId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<WorkOrder>().WithMany().HasForeignKey(x => x.WorkOrderId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<ChargebackPart>(e =>
        {
            e.ToTable("chargeback_parts");
            e.Property(x => x.PartNumber).HasMaxLength(100);
            e.Property(x => x.Description).HasMaxLength(500);
            e.Property(x => x.Quantity).HasPrecision(12, 3);
            e.Property(x => x.UnitCost).HasPrecision(14, 2);
            e.HasIndex(x => new { x.ReportId, x.Seq });
            e.HasOne<ChargebackReport>().WithMany().HasForeignKey(x => x.ReportId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<ChargebackCost>(e =>
        {
            e.ToTable("chargeback_costs");
            e.Property(x => x.Description).HasMaxLength(300);
            e.Property(x => x.Amount).HasPrecision(14, 2);
            e.HasIndex(x => new { x.ReportId, x.Seq });
            e.HasOne<ChargebackReport>().WithMany().HasForeignKey(x => x.ReportId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<FormTemplate>(e =>
        {
            e.ToTable("form_templates");
            e.Property(x => x.Title).HasMaxLength(255);
            e.Property(x => x.TitleKey).HasMaxLength(255);
            e.Property(x => x.Kind).HasMaxLength(20);
            e.Property(x => x.Category).HasMaxLength(120);
            e.Property(x => x.Description).HasMaxLength(1000);
            e.HasIndex(x => x.TitleKey).IsUnique();
            e.HasOne<StoredFile>().WithMany().HasForeignKey(x => x.FileId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<FormAssignment>(e =>
        {
            e.ToTable("form_assignments");
            e.HasKey(x => new { x.ProductLineId, x.TemplateId });
            e.HasOne<ProductLine>().WithMany().HasForeignKey(x => x.ProductLineId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<FormTemplate>().WithMany().HasForeignKey(x => x.TemplateId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<FilledForm>(e =>
        {
            e.ToTable("filled_forms");
            e.Property(x => x.Reference).HasMaxLength(200);
            e.Property(x => x.Status).HasMaxLength(20);
            e.Property(x => x.SignOffNote).HasMaxLength(1000);
            e.HasIndex(x => x.TemplateId);
            e.HasIndex(x => x.WorkOrderId);
            e.HasIndex(x => x.FileId).IsUnique();
            e.HasOne<FormTemplate>().WithMany().HasForeignKey(x => x.TemplateId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<StoredFile>().WithMany().HasForeignKey(x => x.FileId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<WorkOrder>().WithMany().HasForeignKey(x => x.WorkOrderId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<Forms.Built.FormDesign>(e =>
        {
            e.ToTable("form_designs");
            e.Property(x => x.DocumentId).HasMaxLength(40);
            e.Property(x => x.Title).HasMaxLength(255);
            e.Property(x => x.TitleKey).HasMaxLength(255);
            e.Property(x => x.Category).HasMaxLength(120);
            e.Property(x => x.Description).HasMaxLength(1000);
            e.Property(x => x.LibraryKey).HasMaxLength(80);
            e.Property(x => x.RecordPrefix).HasMaxLength(20);
            e.Property(x => x.Status).HasMaxLength(20);
            e.Property(x => x.Rev).HasMaxLength(10);
            e.HasIndex(x => x.TitleKey).IsUnique();
            e.HasIndex(x => x.DocumentId).IsUnique();
        });
        b.Entity<Forms.Built.FormDesignVersion>(e =>
        {
            e.ToTable("form_design_versions");
            e.Property(x => x.DocumentId).HasMaxLength(40);
            e.Property(x => x.Rev).HasMaxLength(10);
            e.Property(x => x.Title).HasMaxLength(255);
            e.Property(x => x.ChangeDescription).HasMaxLength(1000);
            e.HasIndex(x => new { x.DesignId, x.Number }).IsUnique();
            e.HasOne<Forms.Built.FormDesign>().WithMany().HasForeignKey(x => x.DesignId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<Forms.Built.FormEntry>(e =>
        {
            e.ToTable("form_entries");
            e.Property(x => x.RecordNo).HasMaxLength(60);
            e.Property(x => x.RecordPrefix).HasMaxLength(40);
            e.Property(x => x.Reference).HasMaxLength(200);
            e.Property(x => x.Status).HasMaxLength(20);
            e.HasIndex(x => x.RecordNo).IsUnique();
            e.HasIndex(x => new { x.RecordPrefix, x.Year, x.Seq }).IsUnique();
            e.HasIndex(x => x.DesignId);
            e.HasIndex(x => x.WorkOrderId);
            e.HasOne<Forms.Built.FormDesign>().WithMany().HasForeignKey(x => x.DesignId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Forms.Built.FormDesignVersion>().WithMany().HasForeignKey(x => x.VersionId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<WorkOrder>().WithMany().HasForeignKey(x => x.WorkOrderId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne<Part>().WithMany().HasForeignKey(x => x.PartId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne<Drawing>().WithMany().HasForeignKey(x => x.DrawingId).OnDelete(DeleteBehavior.SetNull);
        });
        b.Entity<Forms.Built.FormEntrySignature>(e =>
        {
            e.ToTable("form_entry_signatures");
            e.Property(x => x.BlockKey).HasMaxLength(60);
            e.Property(x => x.Label).HasMaxLength(120);
            e.Property(x => x.Meaning).HasMaxLength(300);
            e.Property(x => x.SignedByName).HasMaxLength(120);
            e.HasIndex(x => new { x.EntryId, x.BlockKey }).IsUnique();
            e.HasOne<Forms.Built.FormEntry>().WithMany().HasForeignKey(x => x.EntryId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<Forms.Built.FormEntryEvent>(e =>
        {
            e.ToTable("form_entry_events");
            e.Property(x => x.UserName).HasMaxLength(120);
            e.Property(x => x.Action).HasMaxLength(60);
            e.Property(x => x.Detail).HasMaxLength(600);
            e.HasIndex(x => new { x.EntryId, x.At });
            e.HasOne<Forms.Built.FormEntry>().WithMany().HasForeignKey(x => x.EntryId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<ProductLine>(e =>
        {
            e.ToTable("product_lines");
            e.Property(x => x.Name).HasMaxLength(120);
            e.Property(x => x.NameKey).HasMaxLength(120);
            e.Property(x => x.Description).HasMaxLength(400);
            e.Property(x => x.NumberCode).HasMaxLength(10);
            e.HasIndex(x => x.NameKey).IsUnique();
        });
        b.Entity<Part>(e =>
        {
            e.ToTable("parts");
            e.Property(x => x.PartNumber).HasMaxLength(100);
            e.Property(x => x.PartKey).HasMaxLength(100);
            e.Property(x => x.Description).HasMaxLength(500);
            e.Property(x => x.DrawingNumber).HasMaxLength(100);
            e.Property(x => x.Customer).HasMaxLength(200);
            e.Property(x => x.Notes).HasMaxLength(2000);
            e.Property(x => x.Attributes).HasMaxLength(8000);
            e.Property(x => x.Upc).HasMaxLength(14);
            e.HasIndex(x => x.PartKey).IsUnique();
            e.HasIndex(x => x.SourceId).IsUnique();
            e.HasIndex(x => x.ProductLineId);
            e.HasOne<ProductLine>().WithMany().HasForeignKey(x => x.ProductLineId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<Drawing>(e =>
        {
            e.ToTable("drawings");
            e.Property(x => x.DrawingNumber).HasMaxLength(100);
            e.Property(x => x.NumberKey).HasMaxLength(100);
            e.Property(x => x.Title).HasMaxLength(300);
            e.Property(x => x.Vendor).HasMaxLength(40);
            e.HasIndex(x => x.SourceFileId);
            e.HasOne<StoredFile>().WithMany().HasForeignKey(x => x.SourceFileId).OnDelete(DeleteBehavior.SetNull);
            // The folder tree mirrors the drawing folders on disk, where the same file name can sit in two folders
            // (and, rarely, two files in one folder differ only by extension or a trailing space). Numbers are not unique.
            e.HasIndex(x => x.NumberKey);
            e.HasIndex(x => x.SourceId).IsUnique();
            e.HasOne<ProductLine>().WithMany().HasForeignKey(x => x.ProductLineId).OnDelete(DeleteBehavior.SetNull);
            e.HasMany(x => x.Revisions).WithOne().HasForeignKey(r => r.DrawingId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<DrawingRevision>(e =>
        {
            e.ToTable("drawing_revisions");
            e.HasIndex(x => new { x.DrawingId, x.Seq }).IsUnique();
            e.Property(x => x.Revision).HasMaxLength(20);
            e.Property(x => x.Status).HasMaxLength(20);
            e.Property(x => x.FileName).HasMaxLength(255);
            e.Property(x => x.StorageKey).HasMaxLength(80);
            e.Property(x => x.ContentType).HasMaxLength(160);
            e.Property(x => x.Note).HasMaxLength(400);
            e.HasIndex(x => x.SourceId).IsUnique();
        });
        b.Entity<PartDrawingLink>(e =>
        {
            e.ToTable("part_drawing_links");
            // Many parts (e.g. each retailer's part number) can link to one drawing; a part can have more than one drawing when the source linked it to several.
            e.HasKey(x => new { x.PartId, x.DrawingId });
            e.Property(x => x.Method).HasMaxLength(20);
            e.HasIndex(x => x.DrawingId);
            e.HasOne<Part>().WithMany().HasForeignKey(x => x.PartId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Drawing>().WithMany().HasForeignKey(x => x.DrawingId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<PartCustomer>(e =>
        {
            e.ToTable("part_customers");
            e.HasKey(x => new { x.PartId, x.CustomerId });
            e.Property(x => x.AddedByName).HasMaxLength(200);
            e.HasIndex(x => x.CustomerId);
            e.HasOne<Part>().WithMany().HasForeignKey(x => x.PartId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<PartBrand>(e =>
        {
            e.ToTable("part_brands");
            e.HasKey(x => new { x.PartId, x.BrandId });
            e.Property(x => x.AddedByName).HasMaxLength(200);
            e.HasIndex(x => x.BrandId);
            e.HasOne<Part>().WithMany().HasForeignKey(x => x.PartId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Brand>().WithMany().HasForeignKey(x => x.BrandId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<Reports.Quality.MonthlyQualityReport>(e =>
        {
            e.ToTable("monthly_quality_reports");
            e.HasIndex(x => new { x.Year, x.Month }).IsUnique();
            e.Property(x => x.Status).HasMaxLength(20);
            e.Property(x => x.FlatRate).HasPrecision(12, 2);
            e.Property(x => x.FinalizedByName).HasMaxLength(200);
            e.Property(x => x.CreatedByName).HasMaxLength(200);
            e.Property(x => x.ReopenReason).HasMaxLength(2000);
        });
        b.Entity<Reports.Quality.MonthlyReportFile>(e =>
        {
            e.ToTable("monthly_quality_report_files");
            e.HasIndex(x => x.ReportId);
            e.Property(x => x.FileType).HasMaxLength(60);
            e.Property(x => x.FileName).HasMaxLength(255);
            e.Property(x => x.ContentType).HasMaxLength(200);
            e.Property(x => x.StorageKey).HasMaxLength(64);
            e.Property(x => x.UploadedByName).HasMaxLength(200);
            e.HasOne<Reports.Quality.MonthlyQualityReport>().WithMany().HasForeignKey(x => x.ReportId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<Brand>(e =>
        {
            e.ToTable("brands");
            e.Property(x => x.Name).HasMaxLength(200);
            e.Property(x => x.NameKey).HasMaxLength(200);
            e.HasIndex(x => x.NameKey).IsUnique();
        });
        b.Entity<Customer>(e =>
        {
            e.ToTable("customers");
            e.Property(x => x.Name).HasMaxLength(200);
            e.Property(x => x.NumberFields).HasMaxLength(500);
            e.Property(x => x.NameKey).HasMaxLength(200);
            e.HasIndex(x => x.NameKey).IsUnique();
        });
        b.Entity<DataProtectionKey>(e => e.ToTable("data_protection_keys"));
        b.Entity<PartAssembly>(e =>
        {
            e.ToTable("part_assemblies");
            e.HasKey(x => x.PartId);
            foreach (var n in PartAssemblyFields.Names) e.Property(n).HasMaxLength(n == nameof(PartAssembly.JinboPn) ? 500 : 100);
            e.HasOne<Part>().WithOne().HasForeignKey<PartAssembly>(x => x.PartId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<Markup>(e =>
        {
            e.ToTable("markups");
            e.HasIndex(x => x.RevisionId);
            e.Property(x => x.Kind).HasMaxLength(10);
            e.Property(x => x.Color).HasMaxLength(9);
            e.Property(x => x.Text).HasMaxLength(500);
            e.HasOne<DrawingRevision>().WithMany().HasForeignKey(x => x.RevisionId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<WorkInstructionFolder>(e =>
        {
            e.ToTable("work_instruction_folders");
            e.Property(x => x.Name).HasMaxLength(200);
            e.Property(x => x.NameKey).HasMaxLength(200);
            // Same name is allowed in different folders, but not twice inside one folder (case-insensitive, like Windows). The name itself is stored exactly as typed.
            e.HasIndex(x => new { x.ParentId, x.NameKey }).IsUnique().AreNullsDistinct(false);
            e.HasOne<WorkInstructionFolder>().WithMany().HasForeignKey(x => x.ParentId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<WorkInstruction>(e =>
        {
            e.ToTable("work_instructions");
            e.Property(x => x.Number).HasMaxLength(100);
            e.Property(x => x.NumberKey).HasMaxLength(100);
            e.Property(x => x.Title).HasMaxLength(300);
            e.Property(x => x.Status).HasMaxLength(20);
            e.Property(x => x.StatusBeforeArchive).HasMaxLength(20);
            e.Property(x => x.RejectReason).HasMaxLength(500);
            e.Property(x => x.InstructionType).HasMaxLength(120);
            e.Property(x => x.DocumentType).HasMaxLength(120);
            e.HasIndex(x => x.NumberKey).IsUnique();
            e.HasOne<ProductLine>().WithMany().HasForeignKey(x => x.ProductLineId).OnDelete(DeleteBehavior.SetNull);
            // Restrict so deleting a folder cannot clear or rewrite the work instructions inside it.
            e.HasOne<WorkInstructionFolder>().WithMany().HasForeignKey(x => x.FolderId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Revisions).WithOne().HasForeignKey(r => r.WorkInstructionId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<WorkInstructionRevision>(e =>
        {
            e.ToTable("work_instruction_revisions");
            e.HasIndex(x => new { x.WorkInstructionId, x.Seq }).IsUnique();
            e.Property(x => x.Revision).HasMaxLength(20);
            e.Property(x => x.FileName).HasMaxLength(255);
            e.Property(x => x.StorageKey).HasMaxLength(80);
            e.Property(x => x.ContentType).HasMaxLength(160);
            e.Property(x => x.Note).HasMaxLength(400);
        });
        b.Entity<Site>(e =>
        {
            e.ToTable("sites");
            e.Property(x => x.Name).HasMaxLength(120);
            e.Property(x => x.NameKey).HasMaxLength(120);
            e.HasIndex(x => x.NameKey).IsUnique();
        });
        b.Entity<User>(e => e.HasOne<Site>().WithMany().HasForeignKey(x => x.SiteId).OnDelete(DeleteBehavior.Restrict));
        b.Entity<InspectionReportLine>(e =>
        {
            e.ToTable("inspection_report_lines");
            e.Property(x => x.Parameter).HasMaxLength(200);
            e.Property(x => x.Specification).HasMaxLength(500);
            e.Property(x => x.Actual).HasMaxLength(500);
            e.Property(x => x.Result).HasMaxLength(80);
            e.HasIndex(x => new { x.InspectionRequestId, x.Seq });
            e.HasOne<InspectionRequest>().WithMany().HasForeignKey(x => x.InspectionRequestId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<RepairProfile>(e =>
        {
            e.ToTable("repair_profiles");
            e.HasIndex(x => x.PartId).IsUnique();
            e.HasOne<Part>().WithMany().HasForeignKey(x => x.PartId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<WorkInstruction>().WithMany().HasForeignKey(x => x.WorkInstructionId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne<Drawing>().WithMany().HasForeignKey(x => x.DrawingId).OnDelete(DeleteBehavior.SetNull);
        });
        b.Entity<RepairProfilePart>(e =>
        {
            e.ToTable("repair_profile_parts");
            e.Property(x => x.PartNumber).HasMaxLength(100);
            e.Property(x => x.Description).HasMaxLength(500);
            e.Property(x => x.Notes).HasMaxLength(1000);
            e.Property(x => x.Quantity).HasPrecision(12, 3);
            e.HasOne<RepairProfile>().WithMany().HasForeignKey(x => x.ProfileId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<NcrRecord>(e =>
        {
            e.ToTable("ncr_records");
            e.Property(x => x.Number).HasMaxLength(20);
            e.Property(x => x.NumberKey).HasMaxLength(20);
            e.Property(x => x.PartNumber).HasMaxLength(200);
            e.Property(x => x.Repairable).HasMaxLength(20);
            e.Property(x => x.Disposition).HasMaxLength(200);
            e.Property(x => x.DispositionReason).HasMaxLength(2000);
            e.Property(x => x.Found).HasMaxLength(4000);
            e.Property(x => x.SourceType).HasMaxLength(40);
            e.Property(x => x.Status).HasMaxLength(20);
            e.HasIndex(x => x.NumberKey).IsUnique();
            e.HasIndex(x => new { x.SourceType, x.SourceId });
            e.HasOne<Part>().WithMany().HasForeignKey(x => x.PartId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne<Drawing>().WithMany().HasForeignKey(x => x.DrawingId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne<WorkOrder>().WithMany().HasForeignKey(x => x.SourceWorkOrderId).OnDelete(DeleteBehavior.SetNull);
        });
        b.Entity<DevelopmentPacket>(e =>
        {
            e.ToTable("development_packets");
            e.Property(x => x.PartNumber).HasMaxLength(100);
            e.Property(x => x.PartKey).HasMaxLength(100);
            e.Property(x => x.Description).HasMaxLength(500);
            e.Property(x => x.Status).HasMaxLength(40);
            e.Property(x => x.ReleaseChoice).HasMaxLength(20);
            e.HasIndex(x => x.PartKey).IsUnique();
            e.HasOne<ProductLine>().WithMany().HasForeignKey(x => x.ProductLineId).OnDelete(DeleteBehavior.SetNull);
        });
        b.Entity<DevelopmentNote>(e =>
        {
            e.ToTable("development_notes");
            e.Property(x => x.Text).HasMaxLength(4000);
            e.Property(x => x.AuthorName).HasMaxLength(200);
            e.HasOne<DevelopmentPacket>().WithMany().HasForeignKey(x => x.PacketId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<DevelopmentDrawing>(e =>
        {
            e.ToTable("development_drawings");
            e.Property(x => x.DrawingNumber).HasMaxLength(100);
            e.Property(x => x.Title).HasMaxLength(300);
            e.Property(x => x.Revision).HasMaxLength(20);
            e.HasOne<DevelopmentPacket>().WithMany().HasForeignKey(x => x.PacketId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<DevelopmentLink>(e =>
        {
            e.ToTable("development_links");
            e.Property(x => x.Kind).HasMaxLength(20);
            e.Property(x => x.Label).HasMaxLength(80);
            e.HasIndex(x => new { x.PacketId, x.Kind, x.TargetId }).IsUnique();
            e.HasOne<DevelopmentPacket>().WithMany().HasForeignKey(x => x.PacketId).OnDelete(DeleteBehavior.Cascade);
        });
    }
}
