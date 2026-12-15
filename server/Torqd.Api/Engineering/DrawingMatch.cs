using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Torqd.Api.Data;
using Torqd.Api.Domain;

namespace Torqd.Api.Engineering;

/// <summary>
/// How a CSA part's Sensen # and Jinbo part # line up with drawings, and how a drawing is labeled Jinbo or Sensen.
/// Nothing here writes a part number or a vendor. Blank stays blank.
/// </summary>
public static partial class DrawingMatch
{
    /// <summary>Jinbo part numbers separated by commas or semicolons, exactly as written, each one tried on its own.</summary>
    public static IEnumerable<string> Tokens(string? jinboPn)
    {
        if (string.IsNullOrWhiteSpace(jinboPn)) yield break;
        foreach (var part in jinboPn.Split([',', ';', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (part.Length > 0) yield return part;
    }

    /// <summary>Upper-case, trimmed, with one trailing -DP ignored. S0387-A0252L-DP and S0387-A0252L are the same Jinbo part.</summary>
    public static string Normalize(string? number)
    {
        var key = DrawingKeys.Key(number);
        return key.EndsWith("-DP", StringComparison.Ordinal) ? key[..^3] : key;
    }

    /// <summary>The letter right after a dash can differ: S0387-A0252L and S0387-B0252L are the same family.</summary>
    public static string Pattern(string normalized)
    {
        var chars = normalized.ToCharArray();
        for (var i = 1; i < chars.Length; i++)
            if (chars[i - 1] == '-' && char.IsLetter(chars[i])) chars[i] = '?';
        return new string(chars);
    }

    public static bool JinboMatches(string partPn, string drawingNumber)
    {
        var a = Normalize(partPn);
        var b = Normalize(drawingNumber);
        if (a.Length == 0 || b.Length == 0) return false;
        if (a == b) return true;
        var pattern = Pattern(a);
        return pattern.Contains('?') && pattern == Pattern(b);
    }

    /// <summary>A drawing whose number, title or folder says OLD is left out of automatic linking.</summary>
    public static bool IsOld(string? drawingNumber, string? title, string? folderPath) =>
        OldToken().IsMatch(drawingNumber ?? "") || OldToken().IsMatch(title ?? "") || OldToken().IsMatch(folderPath ?? "");

    /// <summary>The drawing number with an OLD marker taken off (1234-OLD or 1234 OLD becomes 1234), for finding the file that replaced it.</summary>
    public static string WithoutOld(string? drawingNumber) =>
        Regex.Replace(OldToken().Replace(drawingNumber ?? "", " "), @"\s+", " ").Trim(' ', '-', '_', '(', ')');

    /// <summary>
    /// The label a person sees. A vendor someone typed wins. Otherwise a folder or title that already says Jinbo, J project or Sensen.
    /// Anything else stays unlabeled.
    /// </summary>
    public static string? Label(string? vendor, string? folderPath, string? title)
    {
        if (!string.IsNullOrWhiteSpace(vendor)) return vendor.Trim();
        var text = $"{folderPath}\n{title}";
        if (JinboWord().IsMatch(text) || JProject().IsMatch(text)) return "Jinbo";
        if (SensenWord().IsMatch(text)) return "Sensen";
        return null;
    }

    public static bool BothVendors(IEnumerable<string?> sources)
    {
        var jinbo = false;
        var sensen = false;
        foreach (var s in sources)
        {
            if (string.Equals(s, "Jinbo", StringComparison.OrdinalIgnoreCase)) jinbo = true;
            else if (string.Equals(s, "Sensen", StringComparison.OrdinalIgnoreCase)) sensen = true;
        }
        return jinbo && sensen;
    }

    [GeneratedRegex(@"(^|[^A-Za-z0-9])OLD([^A-Za-z0-9]|$)", RegexOptions.IgnoreCase)]
    private static partial Regex OldToken();

    [GeneratedRegex(@"(^|[^A-Za-z0-9])JINBO([^A-Za-z0-9]|$)", RegexOptions.IgnoreCase)]
    private static partial Regex JinboWord();

    [GeneratedRegex(@"(^|[^A-Za-z0-9])J\s*PROJECT([^A-Za-z0-9]|$)", RegexOptions.IgnoreCase)]
    private static partial Regex JProject();

    [GeneratedRegex(@"(^|[^A-Za-z0-9])SENSEN([^A-Za-z0-9]|$)", RegexOptions.IgnoreCase)]
    private static partial Regex SensenWord();
}

/// <summary>
/// Where a drawing revision's PDF bytes actually are. A revision stores its own copy.
/// A drawing whose file already lives in <c>files</c> (a J project PDF) points at that file with
/// <see cref="Drawing.SourceFileId"/> and an empty revision storage key, so the bytes are not copied.
/// </summary>
public static class DrawingFiles
{
    public sealed record Located(string FileName, string ContentType, string StorageKey, long Size);

    public static async Task<Located?> LocateAsync(TorqdDb db, DrawingRevision rev, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(rev.StorageKey))
            return new Located(rev.FileName, rev.ContentType, rev.StorageKey, rev.Size);
        var sourceId = await db.Drawings.AsNoTracking().Where(d => d.Id == rev.DrawingId).Select(d => d.SourceFileId).FirstOrDefaultAsync(ct);
        if (sourceId is not { } fid) return null;
        var file = await db.Files.AsNoTracking().FirstOrDefaultAsync(f => f.Id == fid, ct);
        if (file is null) return null;
        var ver = await db.FileVersions.AsNoTracking().FirstOrDefaultAsync(v => v.FileId == file.Id && v.Number == file.CurrentVersion, ct);
        if (ver is null || string.IsNullOrWhiteSpace(ver.StorageKey)) return null;
        var name = string.IsNullOrWhiteSpace(rev.FileName) ? file.Name : rev.FileName;
        var type = string.IsNullOrWhiteSpace(rev.ContentType) || rev.ContentType == "application/octet-stream" ? file.ContentType : rev.ContentType;
        return new Located(name, type, ver.StorageKey, ver.Size);
    }
}
