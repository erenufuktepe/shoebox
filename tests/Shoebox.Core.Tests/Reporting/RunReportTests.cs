using System.Text;
using Shoebox.Core.Reporting;
using Shoebox.Core.Tests.TestSupport;

namespace Shoebox.Core.Tests.Reporting;

public class RunReportTests
{
    private static readonly RunSummary Summary = new(
        Copied: 12, AlreadyPresent: 30, NotDownloaded: 4, OverCap: 7, Failed: 1, Recopied: 2,
        Bytes: 5L * 1024 * 1024, Duration: TimeSpan.FromSeconds(83), CapReached: true,
        Failures: [(@"C:\Source\IMG_0009.HEIC", "The copy did not verify after a retry.")]);

    [Fact]
    public void Format_ContainsCountsAndFailures()
    {
        var text = RunReport.Format(Summary);

        Assert.Contains("Copied: 12", text);
        Assert.Contains("Already present: 30", text);
        Assert.Contains("Not downloaded: 4", text);
        Assert.Contains("Over the cap: 7", text);
        Assert.Contains("Failed: 1", text);
        Assert.Contains("Recopied (missing or changed on the drive): 2", text);
        Assert.Contains("Bytes copied: 5,242,880", text);
        Assert.Contains("Duration: 00:01:23", text);
        Assert.Contains("Cap reached: yes", text);
        Assert.Contains("Failures:", text);
        Assert.Contains(@"C:\Source\IMG_0009.HEIC — The copy did not verify after a retry.", text);
    }

    [Fact]
    public void Format_EndsWithVerifyAdvice()
    {
        Assert.EndsWith(
            "Before deleting anything from the iPhone: safely remove the drive, plug it back in, and run Verify drive." + Environment.NewLine,
            RunReport.Format(Summary));
        Assert.EndsWith(
            "Before deleting anything from the iPhone: safely remove the drive, plug it back in, and run Verify drive." + Environment.NewLine,
            RunReport.Format(Summary with { Failed = 0, Failures = [] }));
    }

    [Fact]
    public void Format_WithoutFailures_SaysNone()
    {
        var text = RunReport.Format(Summary with { Failed = 0, Failures = [], CapReached = false });

        Assert.Contains("Cap reached: no", text);
        Assert.Contains("Failures: none", text);
    }

    [Fact]
    public void Save_WritesUnderShoeboxRuns()
    {
        using var target = new TempDir();

        var path = RunReport.Save(target.Path, Summary, new DateTime(2026, 11, 30, 14, 0, 0));

        Assert.Equal(Path.Combine(target.Path, ".shoebox", "runs", "20261130-140000.txt"), path);
        Assert.Equal(RunReport.Format(Summary), File.ReadAllText(path, Encoding.UTF8));
    }
}
