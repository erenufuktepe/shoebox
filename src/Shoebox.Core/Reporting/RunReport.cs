using System.Globalization;
using System.Text;

namespace Shoebox.Core.Reporting;

public sealed record RunSummary(
    int Copied,
    int AlreadyPresent,
    int NotDownloaded,
    int OverCap,
    int Failed,
    int Recopied,
    long Bytes,
    TimeSpan Duration,
    bool CapReached,
    IReadOnlyList<(string Path, string Error)> Failures,
    string? ReportPath = null);

public static class RunReport
{
    public const string VerifyAdvice =
        "Before deleting anything from the iPhone: safely remove the drive, plug it back in, and run Verify drive.";

    public static string Format(RunSummary s)
    {
        var text = new StringBuilder();
        Line(text, $"Copied: {Count(s.Copied)}");
        Line(text, $"Already present: {Count(s.AlreadyPresent)}");
        Line(text, $"Not downloaded: {Count(s.NotDownloaded)}");
        Line(text, $"Over the cap: {Count(s.OverCap)}");
        Line(text, $"Failed: {Count(s.Failed)}");
        Line(text, $"Recopied (missing or changed on the drive): {Count(s.Recopied)}");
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
        Line(text, VerifyAdvice);
        return text.ToString();
    }

    public static string Save(string targetRoot, RunSummary s, DateTime now)
    {
        var folder = Path.Combine(targetRoot, ".shoebox", "runs");
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".txt");
        File.WriteAllText(path, Format(s), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        return path;
    }

    private static string Count(int n) => n.ToString("N0", CultureInfo.InvariantCulture);

    private static void Line(StringBuilder text, string line) => text.Append(line).Append(Environment.NewLine);
}
