using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Torqd.Api.Forms.Built;

/// <summary>
/// What a built form needs before it can be released, from the document format policy (docs/format-policy.rules.json, embedded as a copy):
/// a Document ID shaped TYPE-SUBJECT-NNN with a listed type and subject, a single capital-letter Rev that comes after the last released one,
/// a title, and a change description. The six controlled-document sections are only a note, never a block.
/// </summary>
public static class FormatRules
{
    public sealed record Policy(Regex DocumentId, string Example, IReadOnlyDictionary<string, string> Types, IReadOnlySet<string> Subjects, Regex Rev, IReadOnlyList<string> Sections);

    static readonly Lazy<Policy> Loaded = new(Load);
    public static Policy Rules => Loaded.Value;

    static Policy Load()
    {
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("format-policy.rules.json")
            ?? throw new InvalidOperationException("The embedded format policy is missing.");
        using var doc = JsonDocument.Parse(s);
        var id = doc.RootElement.GetProperty("documentId");
        var types = id.GetProperty("types").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString() ?? "", StringComparer.Ordinal);
        var subjects = id.GetProperty("subjects").EnumerateArray().Select(x => x.GetString()!).ToHashSet(StringComparer.Ordinal);
        var rev = doc.RootElement.GetProperty("fileName").GetProperty("revision").GetString()!;
        var sections = doc.RootElement.GetProperty("sections").GetProperty("required").EnumerateArray().Select(x => x.GetString()!).ToList();
        return new Policy(new Regex(id.GetProperty("pattern").GetString()!), id.GetProperty("example").GetString() ?? "", types, subjects, new Regex(rev), sections);
    }

    public static List<string> DocumentIdProblems(string? documentId)
    {
        var p = new List<string>();
        if (string.IsNullOrWhiteSpace(documentId)) { p.Add("Give the form its Document ID."); return p; }
        var m = Rules.DocumentId.Match(documentId);
        if (!m.Success) { p.Add($"The Document ID must look like {Rules.Example}: a type, a three-letter subject and a three-digit number."); return p; }
        if (!Rules.Types.ContainsKey(m.Groups["type"].Value)) p.Add($"{m.Groups["type"].Value} isn't a document type in the format policy ({string.Join(", ", Rules.Types.Keys)}).");
        if (!Rules.Subjects.Contains(m.Groups["subject"].Value)) p.Add($"{m.Groups["subject"].Value} isn't a subject code in the format policy ({string.Join(", ", Rules.Subjects)}).");
        return p;
    }

    public static List<string> ReleaseProblems(FormDesign d, FormDefinition def, string rev, string change, IReadOnlyCollection<string> previousRevs)
    {
        var p = DocumentIdProblems(d.DocumentId);
        if (string.IsNullOrWhiteSpace(d.Title)) p.Add("Give the form a title.");
        if (string.IsNullOrWhiteSpace(rev)) p.Add("Enter the revision.");
        else if (!Rules.Rev.IsMatch(rev)) p.Add("The revision is a single capital letter (A, B, C …).");
        else if (previousRevs.Contains(rev)) p.Add($"Rev {rev} was already released. Use a new revision.");
        else if (previousRevs.Where(x => Rules.Rev.IsMatch(x)).DefaultIfEmpty("").Max(StringComparer.Ordinal) is { Length: > 0 } last && string.CompareOrdinal(rev, last) < 0)
            p.Add($"Rev {rev} comes before the last released Rev {last}.");
        if (string.IsNullOrWhiteSpace(change)) p.Add("Describe what changed in this revision.");
        else if (change.Length > 1000) p.Add("The change description is too long.");
        return p;
    }

    /// <summary>Advice only: the policy's six numbered sections that the form doesn't have a section for.</summary>
    public static List<string> Notes(FormDefinition def)
    {
        var titles = def.Sections.Select(s => s.Title.Trim().ToLowerInvariant()).ToList();
        var missing = Rules.Sections.Where(req =>
        {
            var name = Regex.Replace(req, @"^\d+\.\d+\s*", "").ToLowerInvariant();
            return !titles.Any(t => t.Contains(name));
        }).ToList();
        return missing.Count == 0 ? [] :
            [$"Note: controlled documents in the format policy carry {string.Join(", ", Rules.Sections)}. This form has no section for {string.Join(", ", missing.Select(m => Regex.Replace(m, @"^\d+\.\d+\s*", "")))}. Release isn't blocked."];
    }
}
