using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Services;

namespace Torqd.Api.Forms.Built;

/// <summary>Audit-category built forms: released ones can be filled, and templates that are not released yet stay without a document number.</summary>
public static class AuditsEndpoints
{
    public static void MapAudits(this WebApplication app)
    {
        app.MapGet("/api/audits", async (TorqdDb db) =>
        {
            var templates = HiddenTemplates.Listed.Where(t => t.Category == "AUDIT")
                .OrderBy(t => t.Title, StringComparer.OrdinalIgnoreCase).ToList();
            var keys = templates.Select(t => t.Key).ToList();
            var designs = await db.FormDesigns.AsNoTracking()
                .Where(d => d.LibraryKey != null && keys.Contains(d.LibraryKey)).ToListAsync();
            var forms = new List<object>();
            foreach (var t in templates)
            {
                var mine = designs.Where(d => d.LibraryKey == t.Key).ToList();
                var released = mine.Where(d => d.Status == DesignStatus.Released && d.CurrentVersion > 0)
                    .OrderBy(d => d.Title, StringComparer.OrdinalIgnoreCase).ToList();
                if (released.Count > 0)
                {
                    foreach (var d in released)
                        forms.Add(new { key = t.Key, title = t.Title, designId = (Guid?)d.Id, documentId = d.DocumentId, rev = d.Rev, released = true });
                }
                else
                {
                    var draft = mine.OrderByDescending(d => d.CreatedAt).FirstOrDefault();
                    forms.Add(new { key = t.Key, title = t.Title, designId = (Guid?)draft?.Id, documentId = (string?)null, rev = (string?)null, released = false });
                }
            }
            var designIds = designs.Select(d => d.Id).ToList();
            var records = await db.FormEntries.AsNoTracking().Where(e => designIds.Contains(e.DesignId))
                .OrderByDescending(e => e.CreatedAt).Take(500)
                .Select(e => new
                {
                    e.Id, e.RecordNo, e.Status, e.Reference, e.DesignId,
                    title = db.FormDesigns.Where(d => d.Id == e.DesignId).Select(d => d.Title).FirstOrDefault(),
                    documentId = db.FormDesigns.Where(d => d.Id == e.DesignId && d.Status == DesignStatus.Released).Select(d => d.DocumentId).FirstOrDefault(),
                }).ToListAsync();
            return Results.Ok(new { forms, records });
        }).RequireAny(Permissions.FormsView, Permissions.FormsFill, Permissions.FormsManage);
    }
}
