using System.Globalization;

namespace Shoebox.Core.Reporting;

public static class IgnoredFiles
{
    private const string NoExtension = "(no extension)";

    public static string ByExtension(IEnumerable<string> paths) =>
        string.Join(", ", paths
            .Select(p => Path.GetExtension(p).ToLowerInvariant())
            .Select(e => e.Length == 0 ? NoExtension : e)
            .GroupBy(e => e, StringComparer.Ordinal)
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => string.Create(CultureInfo.InvariantCulture, $"{g.Key} {g.Count():N0}")));
}
