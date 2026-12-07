namespace Torqd.Api.Files;

/// <summary>
/// Names are kept exactly as typed. These checks only refuse names that can't be stored or exported safely;
/// nothing is ever renamed, trimmed or numbered automatically.
/// </summary>
public static class FileNames
{
    private static readonly char[] Forbidden = ['\\', '/', ':', '*', '?', '"', '<', '>', '|'];

    public static string? Problem(string? name)
    {
        if (string.IsNullOrEmpty(name)) return "A name is required.";
        if (name.Length > 255) return "Names can be up to 255 characters.";
        if (name != name.Trim()) return "Names can't start or end with a space.";
        if (name is "." or "..") return "That name isn't allowed.";
        if (name.EndsWith('.')) return "Names can't end with a dot.";
        if (name.IndexOfAny(Forbidden) >= 0) return "Names can't contain \\ / : * ? \" < > |";
        if (name.Any(char.IsControl)) return "Names can't contain control characters.";
        return null;
    }

    public static string Key(string name) => name.ToLowerInvariant();

    /// <summary>Splits a relative path from a folder upload or zip into its parts, refusing anything that climbs out.</summary>
    public static string[]? SplitPath(string? path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        var parts = path.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0 || parts.Any(p => p is "." or "..")) return null;
        return parts;
    }

    public static string Extension(string name)
    {
        var i = name.LastIndexOf('.');
        return i < 0 ? "" : name[(i + 1)..].ToLowerInvariant();
    }

    /// <summary>The file name without its extension, as typed. A name with no extension is returned as-is.</summary>
    public static string Stem(string name)
    {
        var i = name.LastIndexOf('.');
        return i <= 0 ? name : name[..i];
    }

    /// <summary>
    /// Builds a file name from what the person typed, keeping the original extension. Blank or whitespace uses the original name.
    /// The typed text is used as-is (no numbering, no renaming of existing files). Only Windows-illegal characters are refused.
    /// </summary>
    public static (string? name, string? error) WithTypedName(string original, string? typed)
    {
        if (string.IsNullOrWhiteSpace(typed)) return (original, null);
        var stem = typed.Trim();
        var ext = Extension(original);
        if (ext.Length > 0 && stem.EndsWith("." + ext, StringComparison.OrdinalIgnoreCase))
            stem = stem[..^(ext.Length + 1)];
        var name = ext.Length == 0 ? stem : stem + "." + ext;
        return (name, Problem(name));
    }

    public static bool IsNameProblem(string? err) =>
        err is not null && (err.StartsWith("A name") || err.StartsWith("Names ") || err.StartsWith("That name"));

    private static readonly Dictionary<string, string> Types = new()
    {
        ["xlsx"] = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        ["xlsm"] = "application/vnd.ms-excel.sheet.macroEnabled.12",
        ["xls"] = "application/vnd.ms-excel",
        ["docx"] = "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        ["docm"] = "application/vnd.ms-word.document.macroEnabled.12",
        ["doc"] = "application/msword",
        ["pptx"] = "application/vnd.openxmlformats-officedocument.presentationml.presentation",
        ["pdf"] = "application/pdf",
        ["csv"] = "text/csv",
        ["txt"] = "text/plain",
        ["png"] = "image/png",
        ["jpg"] = "image/jpeg",
        ["jpeg"] = "image/jpeg",
        ["gif"] = "image/gif",
        ["webp"] = "image/webp",
        ["zip"] = "application/zip",
    };

    /// <summary>Content type from the extension; the browser's claim is never trusted.</summary>
    public static string ContentType(string name) => Types.GetValueOrDefault(Extension(name), "application/octet-stream");

    /// <summary>Types that are safe to show inline in the browser.</summary>
    public static bool Inline(string name) => Extension(name) is "pdf" or "png" or "jpg" or "jpeg" or "gif" or "webp";
}
