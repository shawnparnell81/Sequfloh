namespace Torqd.Api.Engineering;

/// <summary>A customer's own number fields, kept on the customer as a comma-separated list of part-number field keys.</summary>
public static class CustomerNumbers
{
    public static List<string> Keys(string? stored) =>
        string.IsNullOrWhiteSpace(stored) ? [] : stored.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(k => PartNumbers.All.Any(d => d.Key == k)).Distinct().ToList();

    public static string? Check(List<string>? keys) =>
        keys?.FirstOrDefault(k => !PartNumbers.All.Any(d => d.Key == k && d.MatchKey)) is { } bad ? $"\"{bad}\" is not a part number field." : null;

    /// <summary>The number fields that are this customer's own by name (Nissan → Nissan VA #), for a new customer added with none ticked.</summary>
    public static List<string> Defaults(string? name) =>
        PartNumbers.All.Where(d => d.MatchKey && d.Customer is { } c && string.Equals(c, name?.Trim(), StringComparison.OrdinalIgnoreCase)).Select(d => d.Key).ToList();

    public static string? Write(List<string>? keys)
    {
        var kept = PartNumbers.All.Where(d => keys?.Contains(d.Key) == true).Select(d => d.Key).ToList();
        return kept.Count == 0 ? null : string.Join(",", kept);
    }
}
