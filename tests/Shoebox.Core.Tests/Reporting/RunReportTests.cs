using System.Text;
using Shoebox.Core.Reporting;
using Shoebox.Core.Tests.TestSupport;

namespace Shoebox.Core.Tests.Reporting;

public class RunReportTests
{
    private static readonly RunSummary Summary = new(
        Scanned: 180, Ignored: 126, IgnoredByExtension: ".aae 120, .avi 6", MetadataUnreadable: 3,
        Copied: 12, AlreadyPresent: 30, NotDownloaded: 4, OverCap: 7, Failed: 1, CopiedAgain: 2,
        Bytes: 5L * 1024 * 1024, Duration: TimeSpan.FromSeconds(83), CapReached: true,
        Failures: [(@"C:\Source\IMG_0009.HEIC", "The copy did not verify after a retry.")],
        MissingEverywhere: ["2024/2024-05 Paris, France/IMG_0001.HEIC", "2024/2024-05 Paris, France/IMG_0002.MOV"]);

    [Fact]
    public void Format_ContainsCountsAndFailures()
    {
        var text = RunReport.Format(Summary);

        Assert.Contains("Copied: 12", text);
        Assert.Contains("Already present: 30", text);
        Assert.Contains("Not downloaded: 4", text);
        Assert.Contains("Over the cap: 7", text);
        Assert.Contains("Failed: 1", text);
        Assert.Contains("Copied again this run: 2", text);
        Assert.Contains("Missing on the drive and no longer in the source: 2", text);
        Assert.Contains("2024/2024-05 Paris, France/IMG_0001.HEIC", text);
        Assert.Contains("2024/2024-05 Paris, France/IMG_0002.MOV", text);
        Assert.Contains("may be gone", text);
        Assert.DoesNotContain("Recopied", text);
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
    public void Format_ShowsScanTotalsAndBalancedCheck()
    {
        var text = RunReport.Format(Summary);

        Assert.Contains("Scanned: 180", text);
        Assert.Contains("Ignored (not a photo or video): 126 (.aae 120, .avi 6)", text);
        Assert.Contains("Metadata unreadable: 3", text);
        Assert.Contains(
            "Check: scanned 180 = copied 12 + already present 30 + not downloaded 4 + over cap 7 + failed 1 + ignored 126: OK",
            text);
    }

    [Fact]
    public void Format_UnbalancedTotals_SayMismatch()
    {
        var text = RunReport.Format(Summary with { Scanned = 181 });

        Assert.Contains(
            "Check: scanned 181 = copied 12 + already present 30 + not downloaded 4 + over cap 7 + failed 1 + ignored 126: MISMATCH",
            text);
    }

    [Fact]
    public void Format_NothingIgnored_HasNoExtensionList()
    {
        var text = RunReport.Format(Summary with { Ignored = 0, IgnoredByExtension = "" });

        Assert.Contains("Ignored (not a photo or video): 0" + Environment.NewLine, text);
    }

    [Fact]
    public void Format_NothingMissing_SaysNone()
    {
        var text = RunReport.Format(Summary with { MissingEverywhere = [] });

        Assert.Contains("Missing on the drive and no longer in the source: 0", text);
        Assert.DoesNotContain("may be gone", text);
    }

    [Fact]
    public void Save_WritesUnderShoeboxRuns()
    {
        using var target = new TempDir();

        var path = RunReport.Save(target.Path, Summary, new DateTime(2026, 11, 30, 14, 0, 0));

        Assert.Equal(Path.Combine(target.Path, ".shoebox", "runs", "20261130-140000.txt"), path);
        Assert.Equal(RunReport.Format(Summary), File.ReadAllText(path, Encoding.UTF8));
    }

    [Fact]
    public void Save_SameSecond_AddsSuffix()
    {
        using var target = new TempDir();
        var now = new DateTime(2026, 11, 30, 14, 0, 5);

        var paths = Enumerable.Range(0, 3).Select(_ => RunReport.Save(target.Path, Summary, now)).ToList();

        Assert.Equal(
            ["20261130-140005.txt", "20261130-140005-2.txt", "20261130-140005-3.txt"],
            paths.Select(Path.GetFileName));
        Assert.All(paths, p => Assert.Equal(RunReport.Format(Summary), File.ReadAllText(p, Encoding.UTF8)));
    }
}
