using System.Globalization;
using System.Text;

namespace Shoebox.Core.Reporting;

public sealed record RunSummary(
    int Scanned,
    int Ignored,
    string IgnoredByExtension,
    int MetadataUnreadable,
    int Copied,
    int AlreadyPresent,
    int NotDownloaded,
    int OverCap,
    int Failed,
    int CopiedAgain,
    long Bytes,
    TimeSpan Duration,
    bool CapReached,
    IReadOnlyList<(string Path, string Error)> Failures,
    IReadOnlyList<string> MissingEverywhere,
    string? ReportPath = null,
    string? ReportError = null);

public static class RunReport
{
    public const string VerifyAdvice =
        "Before deleting anything from the iPhone: safely remove the drive, plug it back in, and run Verify drive.";

    public static string Format(RunSummary s)
    {
        var text = new StringBuilder();
        Line(text, $"Scanned: {Count(s.Scanned)}");
        Line(text, $"Ignored (not a photo or video): {Count(s.Ignored)}" +
            (s.IgnoredByExtension.Length == 0 ? "" : $" ({s.IgnoredByExtension})"));
        Line(text, $"Metadata unreadable: {Count(s.MetadataUnreadable)}");
        Line(text, $"Copied: {Count(s.Copied)}");
        Line(text, $"Already present: {Count(s.AlreadyPresent)}");
        Line(text, $"Not downloaded: {Count(s.NotDownloaded)}");
        Line(text, $"Over the cap: {Count(s.OverCap)}");
        Line(text, $"Failed: {Count(s.Failed)}");
        Line(text, $"Copied again this run: {Count(s.CopiedAgain)}");
        Line(text, $"Missing on the drive and no longer in the source: {Count(s.MissingEverywhere.Count)}");
        if (s.MissingEverywhere.Count > 0)
        {
            Line(text, "These photos may be gone: they are no longer on the drive and Shoebox did not find them " +
                "in the source folder. Check the iPhone and iCloud before deleting anything.");
            foreach (var path in s.MissingEverywhere)
                Line(text, "  " + path);
        }
        Line(text, $"Bytes copied: {s.Bytes.ToString("N0", CultureInfo.InvariantCulture)}");
        Line(text, string.Create(CultureInfo.InvariantCulture,
            $"Duration: {(int)s.Duration.TotalHours:00}:{s.Duration.Minutes:00}:{s.Duration.Seconds:00}"));
        Line(text, $"Cap reached: {(s.CapReached ? "yes" : "no")}");
        if (s.Failures.Count == 0)
        {
            Line(text, "Failures: none");
        }
        else
        {
            Line(text, "Failures:");
            foreach (var (path, error) in s.Failures)
                Line(text, $"{path} — {error}");
        }

        Line(text, "");
        Line(text, Check(s));
        Line(text, VerifyAdvice);
        return text.ToString();
    }

    public static string Save(string targetRoot, RunSummary s, DateTime now)
    {
        var folder = Path.Combine(targetRoot, ".shoebox", "runs");
        Directory.CreateDirectory(folder);
        var stem = now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        var bytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(Format(s));
        for (var n = 1; ; n++)
        {
            var path = Path.Combine(folder, n == 1 ? $"{stem}.txt" : $"{stem}-{n}.txt");
            try
            {
                using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                file.Write(bytes);
                return path;
            }
            catch (IOException) when (File.Exists(path))
            {
            }
        }
    }

    public static RunSummary TrySave(string targetRoot, RunSummary s, DateTime now)
    {
        try
        {
            return s with { ReportPath = Save(targetRoot, s, now), ReportError = null };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return s with { ReportPath = null, ReportError = $"The run report could not be saved: {e.Message}" };
        }
    }

    private static string Check(RunSummary s)
    {
        var accounted = s.Copied + s.AlreadyPresent + s.NotDownloaded + s.OverCap + s.Failed + s.Ignored;
        return $"Check: scanned {Count(s.Scanned)} = copied {Count(s.Copied)} + already present {Count(s.AlreadyPresent)} + " +
            $"not downloaded {Count(s.NotDownloaded)} + over cap {Count(s.OverCap)} + failed {Count(s.Failed)} + " +
            $"ignored {Count(s.Ignored)}: {(accounted == s.Scanned ? "OK" : "MISMATCH")}";
    }

    private static string Count(int n) => n.ToString("N0", CultureInfo.InvariantCulture);

    private static void Line(StringBuilder text, string line) => text.Append(line).Append(Environment.NewLine);
}
