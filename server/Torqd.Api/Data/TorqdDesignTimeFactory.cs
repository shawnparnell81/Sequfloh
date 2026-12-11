using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Torqd.Api.Data;

/// <summary>Used by dotnet ef. The running app does not use this.</summary>
public sealed class TorqdDesignTimeFactory : IDesignTimeDbContextFactory<TorqdDb>
{
    public TorqdDb CreateDbContext(string[] args)
    {
        var b = new DbContextOptionsBuilder<TorqdDb>();
        b.UseNpgsql("Host=localhost;Port=5544;Database=torqd_dev;Username=torqd");
        return new TorqdDb(b.Options);
    }
}
