using Microsoft.EntityFrameworkCore;
using Torqd.Api.Domain;

namespace Torqd.Api.Data;

public class TorqdDb(DbContextOptions<TorqdDb> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<Role> Roles => Set<Role>();
    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();
    public DbSet<UserRole> UserRoles => Set<UserRole>();
    public DbSet<AppSetting> Settings => Set<AppSetting>();
    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();
    public DbSet<Folder> Folders => Set<Folder>();
    public DbSet<StoredFile> Files => Set<StoredFile>();
    public DbSet<FileVersion> FileVersions => Set<FileVersion>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<User>(e =>
        {
            e.ToTable("users");
            e.HasIndex(x => x.Email).IsUnique();
            e.Property(x => x.Email).HasMaxLength(256);
            e.Property(x => x.DisplayName).HasMaxLength(120);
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
        b.Entity<AppSetting>(e =>
        {
            e.ToTable("settings");
            e.HasKey(x => x.Key);
            e.Property(x => x.Key).HasMaxLength(80);
        });
        b.Entity<AuditEntry>(e =>
        {
            e.ToTable("audit_entries");
            e.HasIndex(x => x.At);
            e.Property(x => x.Action).HasMaxLength(40);
            e.Property(x => x.EntityType).HasMaxLength(40);
            e.Property(x => x.EntityId).HasMaxLength(80);
            e.Property(x => x.Summary).HasMaxLength(600);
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
            e.HasIndex(x => new { x.FolderId, x.NameKey }).IsUnique().AreNullsDistinct(false);
            e.HasOne<Folder>().WithMany().HasForeignKey(x => x.FolderId).OnDelete(DeleteBehavior.Restrict);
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
    }
}
