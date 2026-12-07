using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;
using Torqd.Api.Forms.Built;

namespace Torqd.Api.Services;

/// <summary>Thrown when a save would change, move, replace or delete a completed (locked) record. The API turns it into a 409 with <see cref="RecordLock.Message"/>.</summary>
public sealed class LockedRecordException(string message) : InvalidOperationException(message);

/// <summary>
/// Completed Validation and Development records are locked for everyone, Admin included. There is no unlock. The rule is enforced when the
/// database saves (see <see cref="AuditInterceptor"/>), so no screen, endpoint or import can get around it.
/// Anything that creates a completed Validation or Development filled form (an import, a sync) calls <see cref="LockFilledAsync"/> before it saves,
/// after checking <see cref="AppliesTo(string)"/> with the form's kind.
/// </summary>
public static class RecordLock
{
    public const string Message = "This is a completed record. It is locked and can't be edited, saved over, replaced, moved, renamed, deleted or cancelled by anyone.";

    /// <summary>Validation and Development forms lock when completed. Other kinds (general, FAI, salt spray, supplier) do not.</summary>
    public static bool AppliesTo(string kind) => kind is FormKind.Validation or FormKind.Development;

    static readonly Regex SubjectId = new(@"^[A-Za-z]+-(VAL|DEV)-\d+", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>A built form is a Validation or Development form when its Document ID subject is VAL or DEV, or its category says so.</summary>
    public static bool AppliesTo(FormDesign d) =>
        (d.DocumentId is { } id && SubjectId.IsMatch(id.Trim())) || (d.Category?.Trim().ToLowerInvariant() is "validation" or "development");

    /// <summary>
    /// Marks a filled form complete and locks it and its file. The caller saves. A Draft becomes Submitted. Nothing is saved here, so an import can
    /// call it on a new record in the same save that creates it.
    /// </summary>
    public static async Task LockFilledAsync(TorqdDb db, FilledForm f, string? by, DateTime? at = null)
    {
        var now = at ?? DateTime.UtcNow;
        if (f.Status == FilledStatus.Draft) { f.Status = FilledStatus.Submitted; f.SubmittedAt = now; f.SubmittedByName = by; }
        f.LockedAt = now; f.LockedByName = by;
        var file = db.Files.Local.FirstOrDefault(x => x.Id == f.FileId) ?? await db.Files.FirstOrDefaultAsync(x => x.Id == f.FileId);
        if (file is not null) file.LockedAt = now;
    }

    /// <summary>Locks a built-form record and the files attached to it. The caller saves.</summary>
    public static async Task LockEntryAsync(TorqdDb db, FormEntry e, string? by)
    {
        var now = DateTime.UtcNow;
        e.LockedAt = now; e.LockedByName = by;
        foreach (var f in await db.Files.Where(x => x.Scope == FileScope.Entry && x.OwnerId == e.Id).ToListAsync()) f.LockedAt = now;
    }
}
