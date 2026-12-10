using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Endpoints;
using Torqd.Api.Services;

namespace Torqd.Api.Work;

public record SiteSave(string Name, bool IsMain);

/// <summary>The site list starts empty. Shawn types the names. Assigning a site does not limit access.</summary>
public static class SiteEndpoints
{
    public static void MapSites(this WebApplication app)
    {
        var g = app.MapGroup("/api/sites");
        g.MapGet("", async (TorqdDb db) => Results.Ok(await db.Sites.AsNoTracking().OrderBy(s => s.NameKey)
            .Select(s => new { s.Id, s.Name, s.IsMain }).ToListAsync())).RequireAny(Permissions.UsersView, Permissions.UsersManage, Permissions.SettingsManage);
        // Names only, for the work order and inspection forms. A site does not limit what anyone can open.
        g.MapGet("/options", async (TorqdDb db) => Results.Ok(await db.Sites.AsNoTracking().OrderBy(s => s.NameKey)
            .Select(s => new { s.Id, s.Name }).ToListAsync())).RequireAny(Permissions.WoView, Permissions.WoCreate, Permissions.WoEdit, Permissions.InspView, Permissions.InspCreate, Permissions.InspManage, Permissions.UsersView, Permissions.UsersManage, Permissions.SettingsManage);

        g.MapPost("", async (SiteSave req, TorqdDb db, AuditTrail audit) =>
        {
            var s = new Site();
            if (await Apply(db, s, req) is { } err) return Validate.Problem(err.Message, err.Status);
            db.Sites.Add(s);
            await db.SaveChangesAsync();
            await audit.RecordAsync("create", "site", s.Id.ToString(), $"Added site {s.Name}");
            return Results.Created($"/api/sites/{s.Id}", new { id = s.Id });
        }).RequireAny(Permissions.SettingsManage, Permissions.UsersManage);

        g.MapPut("/{id:guid}", async (Guid id, SiteSave req, TorqdDb db, AuditTrail audit) =>
        {
            var s = await db.Sites.FirstOrDefaultAsync(x => x.Id == id);
            if (s is null) return Results.NotFound();
            if (await Apply(db, s, req) is { } err) return Validate.Problem(err.Message, err.Status);
            await db.SaveChangesAsync();
            await audit.RecordAsync("edit", "site", id.ToString(), $"Edited site {s.Name}");
            return Results.Ok(new { id });
        }).RequireAny(Permissions.SettingsManage, Permissions.UsersManage);

        g.MapDelete("/{id:guid}", async (Guid id, TorqdDb db, AuditTrail audit) =>
        {
            var s = await db.Sites.FirstOrDefaultAsync(x => x.Id == id);
            if (s is null) return Results.NotFound();
            if (await db.Users.AnyAsync(u => u.SiteId == id)) return Validate.Problem("Unassign this site from people before deleting it.", 409);
            db.Sites.Remove(s);
            await db.SaveChangesAsync();
            await audit.RecordAsync("delete", "site", id.ToString(), $"Deleted site {s.Name}");
            return Results.NoContent();
        }).RequireAny(Permissions.SettingsManage, Permissions.UsersManage);
    }

    static async Task<(string Message, int Status)?> Apply(TorqdDb db, Site s, SiteSave req)
    {
        var name = (req.Name ?? "").Trim();
        if (name.Length == 0) return ("Give the site a name.", 400);
        if (name.Length > 120) return ("Keep the site name to 120 characters.", 400);
        var key = name.ToLowerInvariant();
        if (await db.Sites.AnyAsync(x => x.NameKey == key && x.Id != s.Id)) return ("There's already a site with that name.", 409);
        s.Name = name; s.NameKey = key; s.IsMain = req.IsMain;
        return null;
    }

    public static async Task<string?> CheckAsync(TorqdDb db, Guid? siteId)
    {
        if (siteId is null) return null;
        return await db.Sites.AnyAsync(s => s.Id == siteId) ? null : "That site isn't on the list.";
    }
}
