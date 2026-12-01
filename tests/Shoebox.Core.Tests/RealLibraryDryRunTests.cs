using System.Diagnostics;
using Shoebox.Core.Copying;
using Shoebox.Core.Options;
using Shoebox.Core.Places;
using Shoebox.Core.Planning;
using Shoebox.Core.Reporting;
using Shoebox.Core.Tests.TestSupport;

namespace Shoebox.Core.Tests;

public sealed class RealLibraryDryRunTests(ITestOutputHelper output)
{
    private static readonly string? Source = Environment.GetEnvironmentVariable("SHOEBOX_SOURCE");

    [Fact]
    public async Task Scan_and_plan_the_real_library_without_copying()
    {
        Assert.SkipUnless(!string.IsNullOrWhiteSpace(Source), "SHOEBOX_SOURCE not set");
        using var target = new TempDir();
        var options = ShoeboxOptions.Default;
        var service = new ShoeboxService(
            GeoNamesPlaceLookup.LoadEmbedded(options.PlaceRadiusKm), new Sha256FileHasher(), TimeProvider.System);
        var before = Snapshot(Source!);

        var scanWatch = Stopwatch.StartNew();
        var session = await service.ScanAsync(Source!, target.Path, options, new Progress<string>(_ => { }), CancellationToken.None);
        scanWatch.Stop();
        var planWatch = Stopwatch.StartNew();
        var (plan, _) = await service.PlanAsync(session, CancellationToken.None);
        planWatch.Stop();

        var eventItems = session.Result.Events.SelectMany(e => e.Items).ToList();
        var screenshots = session.Result.ScreenshotsByYear.SelectMany(y => y.Value).ToList();
        var all = eventItems.Concat(screenshots).ToList();
        var notDownloaded = session.NotDownloaded.Count;

        output.WriteLine($"Scanned files: {all.Count}");
        output.WriteLine($"Not downloaded: {notDownloaded}");
        output.WriteLine($"Scanned (all files): {session.Scanned}");
        output.WriteLine($"Ignored (not a photo or video): {session.Ignored.Count} ({IgnoredFiles.ByExtension(session.Ignored)})");
        output.WriteLine($"Metadata unreadable: {session.MetadataUnreadable}");
        output.WriteLine($"Plan not downloaded (incl. re-checked): {plan.Skipped.Count(x => x.Reason == SkipReason.NotDownloaded)}");
        output.WriteLine($"Events: {session.Result.Events.Count}");
        output.WriteLine($"Screenshots: {screenshots.Count}");
        foreach (var (year, list) in session.Result.ScreenshotsByYear.OrderBy(y => y.Key))
            output.WriteLine($"  Screenshots {year}: {list.Count}");
        output.WriteLine($"Items in events with no place (Unknown): {session.Result.Events.Where(e => e.PlaceLabel is null or "Unknown").Sum(e => e.Items.Count)}");
        output.WriteLine($"Date guessed: {all.Count(i => i.DateGuessed)}");
        output.WriteLine($"Planned jobs: {plan.Jobs.Count}, {plan.Bytes} bytes");
        output.WriteLine($"Skipped: {plan.Skipped.Count}");
        output.WriteLine($"Cap reached: {(plan.CapReached ? "yes" : "no")}");
        output.WriteLine($"Scan seconds: {scanWatch.Elapsed.TotalSeconds:0.0}");
        output.WriteLine($"Plan seconds: {planWatch.Elapsed.TotalSeconds:0.0}");
        output.WriteLine("Largest events:");
        foreach (var e in session.Result.Events.OrderByDescending(e => e.Items.Count).Take(15))
            output.WriteLine($"  {e.Folder}: {e.Items.Count}");

        Assert.Equal(all.Count, all.Select(i => i.File.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal(all.Count + notDownloaded, plan.Jobs.Count + plan.Skipped.Count);
        Assert.Equal([".shoebox"], Directory.GetFileSystemEntries(target.Path).Select(Path.GetFileName).ToArray());
        Assert.Equal(before, Snapshot(Source!));
    }

    private static List<(string Path, long Size, DateTime LastWriteUtc)> Snapshot(string folder) =>
        new DirectoryInfo(folder).EnumerateFiles("*", SearchOption.AllDirectories)
            .Select(f => (f.FullName, f.Length, f.LastWriteTimeUtc))
            .OrderBy(f => f.FullName, StringComparer.Ordinal)
            .ToList();
}
