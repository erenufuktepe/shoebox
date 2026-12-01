using System.Globalization;

namespace Shoebox.App.ViewModels;

public static class Format
{
    private const double Mb = 1024d * 1024;
    private const double Gb = Mb * 1024;

    public static string Count(int n) => n.ToString("N0", CultureInfo.CurrentCulture);

    public static string Bytes(long bytes) => bytes >= Gb
        ? (bytes / Gb).ToString("0.0", CultureInfo.CurrentCulture) + " GB"
        : (bytes / Mb).ToString("0", CultureInfo.CurrentCulture) + " MB";

    public static string Rate(double bytesPerSecond) =>
        (bytesPerSecond / Mb).ToString("0.0", CultureInfo.CurrentCulture) + " MB/s";

    public static string Duration(TimeSpan t) => t.TotalHours >= 1
        ? string.Create(CultureInfo.CurrentCulture, $"{(int)t.TotalHours} h {t.Minutes} min")
        : t.TotalMinutes >= 1
            ? string.Create(CultureInfo.CurrentCulture, $"{(int)t.TotalMinutes} min")
            : string.Create(CultureInfo.CurrentCulture, $"{t.Seconds} s");

    public static string DateRange(DateTime start, DateTime end)
    {
        var culture = CultureInfo.CurrentCulture;
        if (start.Date == end.Date) return start.ToString("MMM d, yyyy", culture);
        var from = start.Year == end.Year ? start.ToString("MMM d", culture) : start.ToString("MMM d, yyyy", culture);
        return $"{from} – {end.ToString("MMM d, yyyy", culture)}";
    }
}
