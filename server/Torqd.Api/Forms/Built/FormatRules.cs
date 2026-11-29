namespace Torqd.Api.Forms.Built;

/// <summary>What a built form needs before it can be released.</summary>
public static class FormatRules
{
    public static List<string> ReleaseProblems(FormDesign d, FormDefinition def, string rev, string change, IReadOnlyCollection<string> previousRevs)
    {
        var p = new List<string>();
        if (string.IsNullOrWhiteSpace(d.DocumentId)) p.Add("Give the form its Document ID.");
        if (string.IsNullOrWhiteSpace(rev)) p.Add("Enter the revision.");
        else if (previousRevs.Contains(rev)) p.Add($"Rev {rev} was already released. Use a new revision.");
        if (string.IsNullOrWhiteSpace(change)) p.Add("Describe what changed in this revision.");
        else if (change.Length > 1000) p.Add("The change description is too long.");
        return p;
    }

    public static List<string> Notes(FormDefinition def) => [];
}
