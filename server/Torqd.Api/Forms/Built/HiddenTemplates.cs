using System.Text.RegularExpressions;

namespace Torqd.Api.Forms.Built;

/// <summary>
/// Library templates for modules TORQ'D handles elsewhere (NCR and complaints have their own screens) are left out of the template library
/// list, the same rule QualGuard uses. Nothing is deleted or changed: a template is hidden when its module, its category or its title names
/// NCR or complaint. Audit templates are listed (Shawn, 12/11/2026): audits are run on built forms. The Repair and Rework authorization
/// templates always stay listed. There is no switch for this.
/// </summary>
public static class HiddenTemplates
{
    public static readonly string[] Modules = ["ncr", "complaints"];

    /// <summary>Whole words only, so "increase" or "auditorium" never match.</summary>
    static readonly Regex Words = new(@"\b(ncrs?|complaints?)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>Repair and rework are the core of the work here, so their templates stay listed even when filed under nonconformance.</summary>
    static readonly Regex KeptTitles = new(@"^\s*(repair|rework) authorization\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static bool IsHiddenCategory(LibraryCategory c) =>
        Modules.Contains(c.ModuleKey) || Words.IsMatch(c.Name) || Words.IsMatch(c.Code.Replace('_', ' '));

    public static bool IsHidden(LibraryTemplate t)
    {
        if (KeptTitles.IsMatch(t.Title)) return false;
        var cat = TemplateLibrary.Categories.FirstOrDefault(c => c.Code == t.Category);
        return Modules.Contains(t.ModuleKey) || Words.IsMatch(t.Title) || (cat is not null && IsHiddenCategory(cat));
    }

    /// <summary>The library templates that are listed.</summary>
    public static IEnumerable<LibraryTemplate> Listed => TemplateLibrary.Templates.Where(t => !IsHidden(t));
}
