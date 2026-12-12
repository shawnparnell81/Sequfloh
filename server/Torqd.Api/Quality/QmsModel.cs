using Microsoft.EntityFrameworkCore;
using Torqd.Api.Domain;
using Torqd.Api.Work;

namespace Torqd.Api.Quality;

/// <summary>Table setup for the quality system records (CAPA, complaints, suppliers, scorecards, SCARs, MRB).</summary>
public static class QmsModel
{
    public static void Configure(ModelBuilder b)
    {
        b.Entity<CapaRecord>(e =>
        {
            e.ToTable("capa_records");
            e.Property(x => x.Number).HasMaxLength(20);
            e.Property(x => x.NumberKey).HasMaxLength(20);
            e.Property(x => x.Title).HasMaxLength(300);
            e.Property(x => x.Kind).HasMaxLength(20);
            e.Property(x => x.Source).HasMaxLength(40);
            e.Property(x => x.Severity).HasMaxLength(20);
            e.Property(x => x.PartNumber).HasMaxLength(200);
            e.Property(x => x.RootCauseMethod).HasMaxLength(40);
            e.Property(x => x.Team).HasMaxLength(1000);
            e.Property(x => x.OwnerName).HasMaxLength(200);
            e.Property(x => x.Status).HasMaxLength(20);
            e.HasIndex(x => x.NumberKey).IsUnique();
            e.HasIndex(x => x.Status);
            e.HasOne<Part>().WithMany().HasForeignKey(x => x.PartId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne<NcrRecord>().WithMany().HasForeignKey(x => x.NcrId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne<ComplaintRecord>().WithMany().HasForeignKey(x => x.ComplaintId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne<Supplier>().WithMany().HasForeignKey(x => x.SupplierId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.SetNull);
        });
        b.Entity<CapaAction>(e =>
        {
            e.ToTable("capa_actions");
            e.Property(x => x.Kind).HasMaxLength(20);
            e.Property(x => x.Description).HasMaxLength(2000);
            e.Property(x => x.OwnerName).HasMaxLength(200);
            e.Property(x => x.VerifiedByName).HasMaxLength(200);
            e.Property(x => x.Status).HasMaxLength(20);
            e.HasIndex(x => x.CapaId);
            e.HasOne<CapaRecord>().WithMany().HasForeignKey(x => x.CapaId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<ComplaintRecord>(e =>
        {
            e.ToTable("complaint_records");
            e.Property(x => x.Number).HasMaxLength(20);
            e.Property(x => x.NumberKey).HasMaxLength(20);
            e.Property(x => x.Title).HasMaxLength(300);
            e.Property(x => x.CustomerName).HasMaxLength(200);
            e.Property(x => x.CustomerReference).HasMaxLength(200);
            e.Property(x => x.Category).HasMaxLength(40);
            e.Property(x => x.Severity).HasMaxLength(20);
            e.Property(x => x.PartNumber).HasMaxLength(200);
            e.Property(x => x.LotOrDateCode).HasMaxLength(200);
            e.Property(x => x.VehicleInfo).HasMaxLength(500);
            e.Property(x => x.ErpReference).HasMaxLength(100);
            e.Property(x => x.Status).HasMaxLength(20);
            e.Property(x => x.ClaimAmount).HasPrecision(12, 2);
            e.HasIndex(x => x.NumberKey).IsUnique();
            e.HasIndex(x => x.Status);
            e.HasIndex(x => x.ErpReference);
            e.HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne<Part>().WithMany().HasForeignKey(x => x.PartId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne<NcrRecord>().WithMany().HasForeignKey(x => x.NcrId).OnDelete(DeleteBehavior.SetNull);
        });
        b.Entity<Supplier>(e =>
        {
            e.ToTable("suppliers");
            e.Property(x => x.Code).HasMaxLength(40);
            e.Property(x => x.CodeKey).HasMaxLength(40);
            e.Property(x => x.Name).HasMaxLength(300);
            e.Property(x => x.Commodity).HasMaxLength(200);
            e.Property(x => x.SupplierType).HasMaxLength(40);
            e.Property(x => x.Certification).HasMaxLength(40);
            e.Property(x => x.Risk).HasMaxLength(20);
            e.Property(x => x.ContactName).HasMaxLength(200);
            e.Property(x => x.ContactEmail).HasMaxLength(256);
            e.Property(x => x.Phone).HasMaxLength(60);
            e.Property(x => x.Country).HasMaxLength(100);
            e.Property(x => x.Status).HasMaxLength(20);
            e.Property(x => x.StatusReason).HasMaxLength(1000);
            e.Property(x => x.ErpId).HasMaxLength(40);
            e.HasIndex(x => x.CodeKey).IsUnique();
            e.HasIndex(x => x.ErpId).IsUnique().HasFilter("\"ErpId\" IS NOT NULL");
        });
        b.Entity<SupplierScorecard>(e =>
        {
            e.ToTable("supplier_scorecards");
            e.Property(x => x.Period).HasMaxLength(40);
            e.Property(x => x.Rating).HasMaxLength(2);
            e.Property(x => x.QualityPpm).HasPrecision(12, 2);
            e.Property(x => x.OnTimePercent).HasPrecision(5, 2);
            e.Property(x => x.Score).HasPrecision(5, 1);
            e.HasIndex(x => new { x.SupplierId, x.Period }).IsUnique();
            e.HasOne<Supplier>().WithMany().HasForeignKey(x => x.SupplierId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<ScarRecord>(e =>
        {
            e.ToTable("scar_records");
            e.Property(x => x.Number).HasMaxLength(20);
            e.Property(x => x.NumberKey).HasMaxLength(20);
            e.Property(x => x.Title).HasMaxLength(300);
            e.Property(x => x.PartNumber).HasMaxLength(200);
            e.Property(x => x.Status).HasMaxLength(30);
            e.HasIndex(x => x.NumberKey).IsUnique();
            e.HasIndex(x => x.SupplierId);
            e.HasOne<Supplier>().WithMany().HasForeignKey(x => x.SupplierId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<NcrRecord>().WithMany().HasForeignKey(x => x.NcrId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne<Part>().WithMany().HasForeignKey(x => x.PartId).OnDelete(DeleteBehavior.SetNull);
        });
        b.Entity<MrbDisposition>(e =>
        {
            e.ToTable("mrb_dispositions");
            e.Property(x => x.Disposition).HasMaxLength(40);
            e.Property(x => x.Justification).HasMaxLength(2000);
            e.Property(x => x.CustomerApprovalReference).HasMaxLength(200);
            e.Property(x => x.Members).HasMaxLength(500);
            e.Property(x => x.ErpReference).HasMaxLength(100);
            e.HasIndex(x => x.NcrId);
            e.HasOne<NcrRecord>().WithMany().HasForeignKey(x => x.NcrId).OnDelete(DeleteBehavior.Cascade);
        });
    }
}
