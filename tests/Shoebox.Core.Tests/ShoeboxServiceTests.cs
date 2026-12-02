using Shoebox.Core.Copying;
using Shoebox.Core.Metadata;
using Shoebox.Core.Model;
using Shoebox.Core.Options;
using Shoebox.Core.Places;
using Shoebox.Core.Reporting;
using Shoebox.Core.Session;
using Shoebox.Core.Tests.TestSupport;

namespace Shoebox.Core.Tests;

public sealed class ShoeboxServiceTests : IDisposable
{
    private const string IstanbulFolder = "2026/2026-07 Istanbul, Türkiye";
    private static readonly DateTime July4 = new(2026, 7, 4, 10, 0, 0);
    private static readonly GeoPoint Sultanahmet = new(41.0054, 28.9768);

    private readonly TempDir _source = new();
    private readonly TempDir _target = new();
    private readonly FakeReader _reader = new();
    private readonly ShoeboxService _service;

    public ShoeboxServiceTests()
    {
        _service = new ShoeboxService(
            new IstanbulEverywhere(), new Sha256FileHasher(),
            new FixedClock(new DateTimeOffset(2026, 11, 30, 14, 0, 0, TimeSpan.Zero)),
            _reader, TimeZoneInfo.Utc);
    }

    public void Dispose()
    {
        _source.Dispose();
        _target.Dispose();
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class IstanbulEverywhere : IPlaceLookup
    {
        public Place? Find(GeoPoint p) => new("Istanbul", null, "Türkiye");
    }

    private sealed class FakeReader : IMetadataReader
    {
        public Dictionary<string, MediaMetadata> ByName { get; } = new(StringComparer.OrdinalIgnoreCase);

        public MediaMetadata Read(string path) =>
            ByName.TryGetValue(Path.GetFileName(path), out var m) ? m : MediaMetadata.Empty;
    }

    private sealed class Ignore<T> : IProgress<T>
    {
        public void Report(T value)
        {
        }
    }

    private sealed class CancelOnFirst(CancellationTokenSource cts) : IProgress<CopyProgress>
    {
        public void Report(CopyProgress value) => cts.Cancel();
    }

    private void AddPhoto(string name, DateTime taken)
    {
        File.WriteAllText(Path.Combine(_source.Path, name), "photo " + name);
        _reader.ByName[name] = MediaMetadata.Empty with { ExifLocal = taken, Location = Sultanahmet, Make = "Apple" };
    }

    private void AddScreenshot(string name, DateTime taken)
    {
        File.WriteAllText(Path.Combine(_source.Path, name), "shot " + name);
        _reader.ByName[name] = MediaMetadata.Empty with { ExifLocal = taken, ScreenshotTag = true };
    }

    private void AddDefaultLibrary()
    {
        AddPhoto("IMG_0001.JPG", July4);
        AddPhoto("IMG_0002.JPG", July4.AddHours(2));
        AddScreenshot("IMG_0003.PNG", new DateTime(2025, 3, 1, 9, 0, 0));
    }

    private string TargetFile(string relative) =>
        Path.Combine(_target.Path, relative.Replace('/', Path.DirectorySeparatorChar));

    private Task<PreviewSession> ScanAsync(ShoeboxOptions? options = null) =>
        _service.ScanAsync(_source.Path, _target.Path, options ?? ShoeboxOptions.Default,
            new Ignore<string>(), CancellationToken.None);

    private async Task<RunSummary> CopyAsync(PreviewSession session)
    {
        var (plan, _) = await _service.PlanAsync(session, CancellationToken.None);
        return await _service.CopyAsync(plan, session, new Ignore<CopyProgress>(), CancellationToken.None);
    }

    private async Task<RunSummary> RunAsync(ShoeboxOptions? options = null) =>
        await CopyAsync(await ScanAsync(options));

    [Fact]
    public async Task FullRun_CopiesIntoEventAndScreenshotFolders()
    {
        AddDefaultLibrary();

        var session = await ScanAsync();
        var (plan, warning) = await _service.PlanAsync(session, CancellationToken.None);
        var summary = await _service.CopyAsync(plan, session, new Ignore<CopyProgress>(), CancellationToken.None);

        Assert.Null(warning);
        Assert.Equal(IstanbulFolder, Assert.Single(session.Result.Events).Folder);
        Assert.Equal(3, summary.Copied);
        Assert.Equal(0, summary.Failed);
        Assert.Equal("photo IMG_0001.JPG", File.ReadAllText(TargetFile($"{IstanbulFolder}/IMG_0001.JPG")));
        Assert.True(File.Exists(TargetFile($"{IstanbulFolder}/IMG_0002.JPG")));
        Assert.True(File.Exists(TargetFile("Screenshots/2025/IMG_0003.PNG")));
        Assert.True(File.Exists(TargetFile(".shoebox/runs/20261130-140000.txt")));
        Assert.Equal(TargetFile(".shoebox/runs/20261130-140000.txt"), summary.ReportPath);
    }

    [Fact]
    public async Task SecondRun_CopiesNothing_AndKeepsFolders()
    {
        AddDefaultLibrary();
        await RunAsync();

        var session = await ScanAsync();
        var summary = await CopyAsync(session);

        var e = Assert.Single(session.Result.Events);
        Assert.True(e.IsExisting);
        Assert.Equal(IstanbulFolder, e.Folder);
        Assert.Equal(2, e.Items.Count);
        Assert.Single(session.Result.ScreenshotsByYear[2025]);
        Assert.Equal(0, summary.Copied);
        Assert.Equal(3, summary.AlreadyPresent);
        Assert.Equal(0, summary.CopiedAgain);
        Assert.Empty(summary.MissingEverywhere);
    }

    [Fact]
    public async Task RenamedEvent_OverCapItems_LandInRenamedFolderNextRun()
    {
        AddPhoto("IMG_0001.JPG", July4);
        AddPhoto("IMG_0002.JPG", July4.AddHours(2));
        var capped = ShoeboxOptions.Default with { CapBytes = 20 };

        var first = await ScanAsync(capped);
        first.RenamePlace(first.Result.Events.Single().Id, "Cappadocia, Türkiye");
        var run1 = await CopyAsync(first);
        var run2 = await RunAsync(capped);

        const string renamed = "2026/2026-07 Cappadocia, Türkiye";
        Assert.Equal(1, run1.Copied);
        Assert.Equal(1, run1.OverCap);
        Assert.True(run1.CapReached);
        Assert.Equal(1, run2.Copied);
        Assert.True(File.Exists(TargetFile($"{renamed}/IMG_0001.JPG")));
        Assert.True(File.Exists(TargetFile($"{renamed}/IMG_0002.JPG")));
        Assert.False(Directory.Exists(TargetFile(IstanbulFolder)));
    }

    [Fact]
    public async Task OverCapEvent_CanBeRenamedBetweenRuns_AndLandsInRenamedFolder()
    {
        AddPhoto("IMG_0001.JPG", July4);
        AddPhoto("IMG_0002.JPG", July4.AddDays(2));
        var capped = ShoeboxOptions.Default with { CapBytes = 20 };
        var run1 = await RunAsync(capped);

        var second = await ScanAsync(capped);
        var overCap = second.Result.Events.Single(e => e.Items.Any(i => i.File.Path.EndsWith("IMG_0002.JPG")));
        Assert.True(overCap.IsExisting);
        Assert.False(second.IsLocked(overCap.Id));
        second.RenamePlace(overCap.Id, "Cappadocia, Türkiye");
        var run2 = await CopyAsync(second);

        Assert.Equal(1, run1.OverCap);
        Assert.Equal(1, run2.Copied);
        Assert.True(File.Exists(TargetFile("2026/2026-07 Cappadocia, Türkiye/IMG_0002.JPG")));
        Assert.True(File.Exists(TargetFile($"{IstanbulFolder}/IMG_0001.JPG")));
        Assert.False(File.Exists(TargetFile($"{IstanbulFolder}/IMG_0002.JPG")));
    }

    [Fact]
    public async Task CopiedEvent_StaysLocked_AfterItsSourceFilesAreDeleted()
    {
        AddPhoto("IMG_0001.JPG", July4);
        await RunAsync();
        File.Delete(Path.Combine(_source.Path, "IMG_0001.JPG"));
        AddPhoto("IMG_0002.JPG", July4.AddHours(3));

        var session = await ScanAsync();
        var e = Assert.Single(session.Result.Events);

        Assert.True(e.IsExisting);
        Assert.True(session.IsLocked(e.Id));
        Assert.Throws<InvalidOperationException>(() => session.RenamePlace(e.Id, "Paris, France"));
        var summary = await CopyAsync(session);
        Assert.Equal(1, summary.Copied);
        Assert.True(File.Exists(TargetFile($"{IstanbulFolder}/IMG_0001.JPG")));
        Assert.True(File.Exists(TargetFile($"{IstanbulFolder}/IMG_0002.JPG")));
    }

    [Fact]
    public async Task CopiedEvent_StaysLocked_WhenSourceFileWasRedownloaded()
    {
        AddPhoto("IMG_0001.JPG", July4);
        await RunAsync();
        File.SetLastWriteTimeUtc(Path.Combine(_source.Path, "IMG_0001.JPG"), new DateTime(2026, 9, 1, 0, 0, 0, DateTimeKind.Utc));
        AddPhoto("IMG_0002.JPG", July4.AddHours(3));

        var session = await ScanAsync();
        var e = Assert.Single(session.Result.Events);

        Assert.True(session.IsLocked(e.Id));
        Assert.Throws<InvalidOperationException>(() => session.RenamePlace(e.Id, "Paris, France"));
        await CopyAsync(session);
        Assert.True(File.Exists(TargetFile($"{IstanbulFolder}/IMG_0002.JPG")));
        Assert.False(Directory.Exists(TargetFile("2026/2026-07 Paris, France")));
    }

    [Fact]
    public async Task DeletedTargetFile_IsRecopied()
    {
        AddDefaultLibrary();
        await RunAsync();
        File.Delete(TargetFile($"{IstanbulFolder}/IMG_0002.JPG"));

        var summary = await RunAsync();

        Assert.Equal(1, summary.CopiedAgain);
        Assert.Empty(summary.MissingEverywhere);
        Assert.Equal(1, summary.Copied);
        Assert.Equal(2, summary.AlreadyPresent);
        Assert.Equal("photo IMG_0002.JPG", File.ReadAllText(TargetFile($"{IstanbulFolder}/IMG_0002.JPG")));
    }

    [Fact]
    public async Task FileGoneFromDriveAndSource_IsReportedOnce()
    {
        AddDefaultLibrary();
        await RunAsync();
        File.Delete(TargetFile($"{IstanbulFolder}/IMG_0002.JPG"));
        File.Delete(Path.Combine(_source.Path, "IMG_0002.JPG"));

        var summary = await RunAsync();
        var report = File.ReadAllText(summary.ReportPath!);
        var next = await RunAsync();

        Assert.Equal(0, summary.CopiedAgain);
        Assert.Equal([$"{IstanbulFolder}/IMG_0002.JPG"], summary.MissingEverywhere);
        Assert.Contains("Missing on the drive and no longer in the source: 1", report);
        Assert.Contains($"{IstanbulFolder}/IMG_0002.JPG", report);
        Assert.Empty(next.MissingEverywhere);
    }

    [Fact]
    public async Task VerifyDropped_FileGoneFromSource_IsReportedNextRun()
    {
        AddDefaultLibrary();
        await RunAsync();
        var corrupted = TargetFile($"{IstanbulFolder}/IMG_0001.JPG");
        File.WriteAllText(corrupted, "photo IMG_0001.JPX");
        await _service.VerifyDriveAsync(_target.Path, new Ignore<CopyProgress>(), CancellationToken.None);
        File.Delete(Path.Combine(_source.Path, "IMG_0001.JPG"));

        var summary = await RunAsync();

        Assert.Equal([$"{IstanbulFolder}/IMG_0001.JPG"], summary.MissingEverywhere);
        Assert.Equal(0, summary.CopiedAgain);
    }

    [Fact]
    public async Task DroppedFile_LeftOverCap_IsReportedWhenFinallyCopied()
    {
        AddDefaultLibrary();
        await RunAsync();
        File.Delete(TargetFile($"{IstanbulFolder}/IMG_0002.JPG"));

        var capped = await RunAsync(ShoeboxOptions.Default with { CapBytes = 1 });
        var later = await RunAsync();

        Assert.Equal(0, capped.CopiedAgain);
        Assert.Equal(1, capped.OverCap);
        Assert.Equal(1, later.CopiedAgain);
    }

    [Fact]
    public async Task SourceVanishesAfterScan_PlannedThenFailed_RunContinues()
    {
        AddDefaultLibrary();
        await RunAsync();
        AddPhoto("IMG_0004.JPG", July4.AddHours(3));
        AddPhoto("IMG_0005.JPG", July4.AddHours(4));
        var session = await ScanAsync();
        File.Delete(Path.Combine(_source.Path, "IMG_0004.JPG"));

        var (plan, _) = await _service.PlanAsync(session, CancellationToken.None);
        var summary = await _service.CopyAsync(plan, session, new Ignore<CopyProgress>(), CancellationToken.None);

        Assert.Equal(2, plan.Jobs.Count);
        Assert.Equal(1, summary.Copied);
        Assert.Equal(1, summary.Failed);
        Assert.EndsWith("IMG_0004.JPG", Assert.Single(summary.Failures).Path);
        Assert.True(File.Exists(TargetFile($"{IstanbulFolder}/IMG_0005.JPG")));
    }

    [Fact]
    public async Task ScanTotals_CountIgnoredAndUnreadable_AndReportBalances()
    {
        AddDefaultLibrary();
        File.WriteAllText(Path.Combine(_source.Path, "IMG_0001.AAE"), "edit sidecar");
        File.WriteAllText(Path.Combine(_source.Path, "clip.avi"), "old video");
        File.WriteAllText(Path.Combine(_source.Path, "IMG_0009.HEIC"), "broken");
        _reader.ByName["IMG_0009.HEIC"] = MediaMetadata.Unreadable;

        var session = await ScanAsync();
        var summary = await CopyAsync(session);
        var report = File.ReadAllText(summary.ReportPath!);

        Assert.Equal(6, session.Scanned);
        Assert.Equal(2, session.Ignored.Count);
        Assert.Equal(1, session.MetadataUnreadable);
        Assert.Equal(6, summary.Scanned);
        Assert.Equal(2, summary.Ignored);
        Assert.Equal(".aae 1, .avi 1", summary.IgnoredByExtension);
        Assert.Equal(1, summary.MetadataUnreadable);
        Assert.Contains(
            "Check: scanned 6 = copied 4 + already present 0 + not downloaded 0 + over cap 0 + failed 0 + ignored 2: OK",
            report);
    }

    [Fact]
    public async Task TargetInsideSource_Rejected()
    {
        AddDefaultLibrary();
        var inside = Directory.CreateDirectory(Path.Combine(_source.Path, "Backup")).FullName;

        await Assert.ThrowsAsync<ArgumentException>(() => _service.ScanAsync(
            _source.Path, inside, ShoeboxOptions.Default, new Ignore<string>(), CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() => _service.ScanAsync(
            _source.Path, _source.Path + Path.DirectorySeparatorChar, ShoeboxOptions.Default,
            new Ignore<string>(), CancellationToken.None));
        await Assert.ThrowsAsync<ArgumentException>(() => _service.ScanAsync(
            _source.Path, Path.Combine(_target.Path, "missing"), ShoeboxOptions.Default,
            new Ignore<string>(), CancellationToken.None));
        Assert.False(Directory.Exists(Path.Combine(inside, ".shoebox")));
    }

    [Fact]
    public async Task SourceUnchanged_AfterFullRun()
    {
        AddDefaultLibrary();
        var before = Snapshot(_source.Path);

        await RunAsync();
        await _service.VerifyDriveAsync(_target.Path, new Ignore<CopyProgress>(), CancellationToken.None);
        await RunAsync();

        Assert.Equal(before, Snapshot(_source.Path));
    }

    [Fact]
    public async Task VerifyDrive_FindsCorruptedFile()
    {
        AddDefaultLibrary();
        await RunAsync();
        Assert.Empty((await _service.VerifyDriveAsync(_target.Path, new Ignore<CopyProgress>(), CancellationToken.None)).Bad);
        var corrupted = TargetFile($"{IstanbulFolder}/IMG_0001.JPG");
        var bytes = File.ReadAllBytes(corrupted);
        bytes[0] ^= 0xFF;
        File.WriteAllBytes(corrupted, bytes);

        var verified = await _service.VerifyDriveAsync(_target.Path, new Ignore<CopyProgress>(), CancellationToken.None);
        var summary = await RunAsync();

        Assert.Equal($"{IstanbulFolder}/IMG_0001.JPG", Assert.Single(verified.Bad).RelativePath);
        Assert.Equal(1, summary.Copied);
        Assert.Equal(1, summary.CopiedAgain);
        Assert.Equal("photo IMG_0001.JPG", File.ReadAllText(TargetFile($"{IstanbulFolder}/IMG_0001 (2).JPG")));
    }

    [Fact]
    public async Task VerifyDrive_ReportsCheckedFilesAndBytes()
    {
        AddDefaultLibrary();
        await RunAsync();
        var expectedBytes = Directory.GetFiles(_source.Path).Sum(p => new FileInfo(p).Length);

        var verified = await _service.VerifyDriveAsync(_target.Path, new Ignore<CopyProgress>(), CancellationToken.None);

        Assert.Equal(3, verified.Checked);
        Assert.Equal(expectedBytes, verified.Bytes);
        Assert.Empty(verified.Bad);
    }

    [Fact]
    public async Task VerifyDrive_FolderWithoutIndex_RefusesAndCreatesNothing()
    {
        var e = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _service.VerifyDriveAsync(_target.Path, new Ignore<CopyProgress>(), CancellationToken.None));

        Assert.Equal("This folder has no Shoebox backup to verify.", e.Message);
        Assert.Empty(Directory.GetFileSystemEntries(_target.Path));
    }

    [Fact]
    public async Task ReportCannotBeSaved_SummaryStillReturned()
    {
        AddDefaultLibrary();
        var session = await ScanAsync();
        var (plan, _) = await _service.PlanAsync(session, CancellationToken.None);
        File.WriteAllText(TargetFile(".shoebox/runs"), "a file where the runs folder should be");

        var summary = await _service.CopyAsync(plan, session, new Ignore<CopyProgress>(), CancellationToken.None);

        Assert.Equal(3, summary.Copied);
        Assert.Null(summary.ReportPath);
        Assert.NotNull(summary.ReportError);
        Assert.StartsWith("The run report could not be saved", summary.ReportError);
    }

    [Fact]
    public async Task CancelledCopy_Throws_AndWritesNoReport()
    {
        AddDefaultLibrary();
        var session = await ScanAsync();
        var (plan, _) = await _service.PlanAsync(session, CancellationToken.None);
        using var cts = new CancellationTokenSource();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            _service.CopyAsync(plan, session, new CancelOnFirst(cts), cts.Token));

        Assert.False(Directory.Exists(TargetFile(".shoebox/runs")));
    }

    private static List<string> Snapshot(string root) =>
        new DirectoryInfo(root).EnumerateFiles("*", SearchOption.AllDirectories)
            .OrderBy(f => f.FullName, StringComparer.Ordinal)
            .Select(f => $"{f.FullName}|{f.Length}|{f.LastWriteTimeUtc.Ticks}|{f.CreationTimeUtc.Ticks}|{f.Attributes}")
            .ToList();
}
