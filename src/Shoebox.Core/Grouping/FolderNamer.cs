using System.Globalization;

namespace Shoebox.Core.Grouping;

public static class FolderNamer
{
    private const string Unknown = "Unknown";

    private static readonly char[] InvalidChars = ['\\', '/', ':', '*', '?', '"', '<', '>', '|'];

    public static string EventFolder(DateTime start, string? placeLabel)
    {
        var year = start.ToString("yyyy", CultureInfo.InvariantCulture);
        var month = start.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        return $"{year}/{month} {Sanitize(placeLabel ?? string.Empty)}";
    }

    public static string ScreenshotFolder(int year) =>
        $"Screenshots/{year.ToString(CultureInfo.InvariantCulture)}";

    public static string Sanitize(string name)
    {
        var kept = new string(name.Where(c => !InvalidChars.Contains(c) && !char.IsControl(c)).ToArray());
        var trimmed = kept.TrimEnd('.', ' ');
        return trimmed.Length == 0 ? Unknown : trimmed;
    }
}
