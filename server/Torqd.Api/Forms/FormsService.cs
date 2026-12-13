using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Files;
using Torqd.Api.Services;

namespace Torqd.Api.Forms;

/// <summary>Making filled copies. The blank (or the copy being reused) is read, never written.</summary>
public class FormsService(TorqdDb db, IFileStore store, FileService files)
{
    /// <summary>Starts a filled copy of a blank, keeping the blank's exact file name. On a work order it also shows in the order's files.</summary>
    public async Task<(FilledForm? filled, string? error)> FillAsync(FormTemplate t, Guid? workOrderId, string? reference, Actor actor, CancellationToken ct, string? fileName = null)
    {
        var blank = await db.Files.AsNoTracking().FirstAsync(f => f.Id == t.FileId, ct);
        return await CopyFileAsync(blank, t.Id, workOrderId, reference, null, actor, $"Started from the blank, version {blank.CurrentVersion}", ct, fileName);
    }

    /// <summary>Copy to reuse: a new Draft with the current contents of an existing filled copy.</summary>
    public async Task<(FilledForm? filled, string? error)> ReuseAsync(FilledForm src, Guid? workOrderId, string? reference, Actor actor, CancellationToken ct, string? fileName = null)
    {
        var file = await db.Files.AsNoTracking().FirstAsync(f => f.Id == src.FileId, ct);
        return await CopyFileAsync(file, src.TemplateId, workOrderId, reference, src.Id, actor, "Copied to reuse", ct, fileName);
    }

    private async Task<(FilledForm?, string?)> CopyFileAsync(StoredFile source, Guid templateId, Guid? workOrderId, string? reference, Guid? copiedFrom, Actor actor, string note, CancellationToken ct, string? fileName = null)
    {
        var (name, nameErr) = FileNames.WithTypedName(source.Name, fileName);
        if (nameErr is not null) return (null, nameErr);
        if ((reference?.Length ?? 0) > 200) return (null, "The reference is too long.");
        if (workOrderId is { } w && !await db.WorkOrders.AnyAsync(x => x.Id == w && WoStatus.Open.Contains(x.Status), ct))
            return (null, "That work order isn't open.");
        var templateVersion = copiedFrom is null ? source.CurrentVersion
            : await db.FilledForms.Where(f => f.Id == copiedFrom).Select(f => f.TemplateVersion).FirstAsync(ct);
        var v = await db.FileVersions.AsNoTracking().FirstAsync(x => x.FileId == source.Id && x.Number == source.CurrentVersion, ct);
        var ms = new MemoryStream();
        await using (var src = await store.OpenReadAsync(v.StorageKey, ct)) await src.CopyToAsync(ms, ct);
        ms.Position = 0;
        // A new copy started on a work order begins with that order's part and drawing numbers. A copy to reuse keeps what it already says.
        // On an FAI order the inspector is the person starting the copy, if they have clocked on to the order. It stays editable in the form.
        if (workOrderId is { } orderId && copiedFrom is null)
        {
            var order = await db.WorkOrders.AsNoTracking().Where(x => x.Id == orderId).Select(x => new { x.PartNumber, x.DrawingNumber, fai = db.WorkOrderTypes.Any(t => t.Id == x.TypeId && t.Kind == WoKind.Fai) }).FirstAsync(ct);
            var clockedOn = order.fai && actor.Id is { } userId
                && await db.TimeEntries.AnyAsync(x => x.WorkOrderId == orderId && x.UserId == userId, ct);
            ms = new MemoryStream(OrderNumbersFill.Apply(ms.ToArray(), name!, order.PartNumber, order.DrawingNumber, clockedOn ? actor.Name : null));
        }
        var filled = new FilledForm
        {
            TemplateId = templateId, WorkOrderId = workOrderId, Reference = string.IsNullOrWhiteSpace(reference) ? null : reference.Trim(),
            TemplateVersion = templateVersion, CopiedFromId = copiedFrom, CreatedByName = actor.Name, UpdatedByName = actor.Name,
        };
        var r = await files.AddOwnedAsync(FileScope.Filled, filled.Id, workOrderId, name!, ms, actor, note, ct);
        if (r.File is null) return (null, r.Message ?? "Couldn't copy the form.");
        filled.FileId = r.File.Id;
        db.FilledForms.Add(filled);
        await db.SaveChangesAsync(ct);
        return (filled, null);
    }

    /// <summary>A file that is a filled form can only change while it's a Draft.</summary>
    public async Task<string?> LockedAsync(Guid fileId) =>
        await db.FilledForms.AnyAsync(f => f.FileId == fileId && f.LockedAt != null) ? RecordLock.Message
        : await db.FilledForms.Where(f => f.FileId == fileId).Select(f => f.Status).FirstOrDefaultAsync() is { } s && s != FilledStatus.Draft
            ? $"This form is {s.ToLowerInvariant()}. Reopen it to change it." : null;
}
