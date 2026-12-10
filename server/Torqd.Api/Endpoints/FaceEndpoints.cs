using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Net.Http.Headers;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Services;

namespace Torqd.Api.Endpoints;

public record PresenceRequest(string? Presence);

/// <summary>Profile photos and the On floor / Break / Off status dot. Each person sets their own; everyone signed in can see them.</summary>
public static class FaceEndpoints
{
    public const int PhotoMax = 512 * 1024, FormOverhead = 16 * 1024;
    public static readonly string[] Presences = ["floor", "break", "off"];

    public static void MapFaces(WebApplication app)
    {
        app.MapGet("/api/people/faces", async (TorqdDb db) =>
            Results.Ok(await db.Users.AsNoTracking().Where(u => u.IsActive && (u.PhotoAt != null || u.Presence != null))
                .Select(u => new { u.Id, u.PhotoAt, u.Presence }).ToListAsync())).RequireAny();

        app.MapGet("/api/people/{id:guid}/photo", async (Guid id, TorqdDb db, HttpContext http) =>
        {
            var photo = await db.UserPhotos.AsNoTracking().FirstOrDefaultAsync(p => p.UserId == id);
            if (photo is null) return Results.NotFound();
            // The browser keeps a copy but asks again each time, so a signed-out browser can't reopen photos; an unchanged photo costs a 304.
            var etag = $"\"{photo.UpdatedAt.Ticks}\"";
            http.Response.Headers[HeaderNames.CacheControl] = "private, no-cache";
            http.Response.Headers[HeaderNames.ETag] = etag;
            if (http.Request.Headers.IfNoneMatch.ToString() == etag) return Results.StatusCode(StatusCodes.Status304NotModified);
            return Results.File(photo.Bytes, photo.ContentType);
        }).RequireAny();

        app.MapPost("/api/me/photo", async (HttpRequest request, TorqdDb db, CurrentUser current, CancellationToken ct) =>
        {
            var me = await current.GetAsync();
            if (me is null) return Results.Unauthorized();
            if (!request.HasFormContentType) return Validate.Problem("Send the photo as a form upload.");
            if (request.ContentLength > PhotoMax + FormOverhead) return Validate.Problem("The photo can be up to 512 KB.");
            var file = (await request.ReadFormAsync(ct)).Files.GetFile("file");
            if (file is null) return Validate.Problem("Choose a photo.");
            if (file.Length > PhotoMax) return Validate.Problem("The photo can be up to 512 KB.");
            using var ms = new MemoryStream();
            await file.CopyToAsync(ms, ct);
            var bytes = ms.ToArray();
            if (CompanyEndpoints.ImageType(bytes) is not { } type) return Validate.Problem("The photo must be a PNG, JPG, GIF or WebP image.");
            var user = await db.Users.FirstAsync(u => u.Id == me.Id, ct);
            var photo = await db.UserPhotos.FirstOrDefaultAsync(p => p.UserId == me.Id, ct);
            if (photo is null) db.UserPhotos.Add(photo = new UserPhoto { UserId = me.Id });
            photo.Bytes = bytes; photo.ContentType = type; photo.UpdatedAt = DateTime.UtcNow;
            user.PhotoAt = photo.UpdatedAt;
            await db.SaveChangesAsync(ct);
            return Results.Ok(new { user.PhotoAt });
        }).RequireAny().WithMetadata(new RequestSizeLimitAttribute(PhotoMax + FormOverhead));

        app.MapDelete("/api/me/photo", async (TorqdDb db, CurrentUser current) =>
        {
            var me = await current.GetAsync();
            if (me is null) return Results.Unauthorized();
            var user = await db.Users.FirstAsync(u => u.Id == me.Id);
            await db.UserPhotos.Where(p => p.UserId == me.Id).ExecuteDeleteAsync();
            user.PhotoAt = null;
            await db.SaveChangesAsync();
            return Results.Ok(new { user.PhotoAt });
        }).RequireAny();

        app.MapPut("/api/me/presence", async (PresenceRequest req, TorqdDb db, CurrentUser current) =>
        {
            var me = await current.GetAsync();
            if (me is null) return Results.Unauthorized();
            var value = string.IsNullOrWhiteSpace(req.Presence) ? null : req.Presence.Trim().ToLowerInvariant();
            if (value is not null && !Presences.Contains(value)) return Validate.Problem("Pick On floor, Break or Off.");
            var user = await db.Users.FirstAsync(u => u.Id == me.Id);
            user.Presence = value;
            await db.SaveChangesAsync();
            return Results.Ok(new { user.Presence });
        }).RequireAny();
    }
}
