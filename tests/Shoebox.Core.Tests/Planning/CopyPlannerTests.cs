using Shoebox.Core.Copying;
using Shoebox.Core.Grouping;
using Shoebox.Core.Index;
using Shoebox.Core.Model;
using Shoebox.Core.Options;
using Shoebox.Core.Planning;
using Shoebox.Core.Tests.TestSupport;

namespace Shoebox.Core.Tests.Planning;

public class CopyPlannerTests
{
    private static readonly DateTime T = new(2026, 6, 1, 10, 0, 0);
    private const string Folder = "2026/2026-06 X";

    private sealed class FakeHasher(Func<string, string> hash) : IFileHasher
    {
        public List<string> Calls { get; } = new();

        public string Hash(string path, CancellationToken ct)
        {
            Calls.Add(path);
            return hash(path);
        }
    }

    private static PhotoEvent Event(DateTime start, params MediaItem[] items)
    {
        var e = new PhotoEvent { Start = start, End = start, Folder = Folder };
        e.Items.AddRange(items);
        return e;
    }

    private static GroupingResult Grouping(params PhotoEvent[] events) =>
        new(events, new Dictionary<int, List<MediaItem>>());

    private static CopyPlan Plan(
        TempDir target,
        TargetIndex index,
        IFileHasher hasher,
        GroupingResult grouping,
        long cap = long.MaxValue,
        IReadOnlyList<string>? notDownloaded = null,
        Func<string, FileAttributes>? attributes = null) =>
        new CopyPlanner(index, hasher, ShoeboxOptions.Default with { CapBytes = cap }, attributes ?? (_ => FileAttributes.Normal))
            .Plan(grouping, notDownloaded ?? [], target.Path, CancellationToken.None);

    private static IndexedFile Indexed(string hash, long size, string sourcePath, DateTime writeUtc, string rel = "old/a.jpg") =>
        new(hash, size, rel, sourcePath, size, writeUtc, null);

    [Fact]
    public void KnownSource_Skipped_WithoutHashing()
    {
        using var target = new TempDir();
        using var index = TargetIndex.Open(target.Path);
        var item = Items.Photo("IMG_1.HEIC", T);
        index.TryAddFile(Indexed("h", item.File.Size, item.File.Path, item.File.LastWriteTimeUtc));
        var hasher = new FakeHasher(_ => "x");

        var plan = Plan(target, index, hasher, Grouping(Event(T, item)));

        Assert.Empty(plan.Jobs);
        Assert.Empty(hasher.Calls);
        Assert.Equal([(item.File.Path, SkipReason.AlreadyPresent)], plan.Skipped);
    }

    [Fact]
    public void SameSizeSameHash_Skipped_AsAlreadyPresent()
    {
        using var target = new TempDir();
        using var index = TargetIndex.Open(target.Path);
        var item = Items.Photo("IMG_1.HEIC", T);
        index.TryAddFile(Indexed("same", item.File.Size, @"C:\Elsewhere\a.heic", T));
        var hasher = new FakeHasher(_ => "same");

        var plan = Plan(target, index, hasher, Grouping(Event(T, item)));

        Assert.Empty(plan.Jobs);
        Assert.Single(hasher.Calls);
        Assert.Equal([(item.File.Path, SkipReason.AlreadyPresent)], plan.Skipped);
    }

    [Fact]
    public void SourceVanishedBeforeHash_IsPlanned()
    {
        using var target = new TempDir();
        using var index = TargetIndex.Open(target.Path);
        var gone = Items.Photo("IMG_1.HEIC", T);
        var locked = Items.Photo("IMG_2.HEIC", T.AddMinutes(1));
        index.TryAddFile(Indexed("other", gone.File.Size, @"C:\Elsewhere\a.heic", T));
        var hasher = new FakeHasher(p => p == gone.File.Path
            ? throw new FileNotFoundException("gone", p)
            : throw new UnauthorizedAccessException("locked"));

        var plan = Plan(target, index, hasher, Grouping(Event(T, gone, locked)));

        Assert.Equal([gone.File.Path, locked.File.Path], plan.Jobs.Select(j => j.SourcePath));
        Assert.Empty(plan.Skipped);
    }

    [Fact]
    public void SourceBackInTheCloud_SkippedAsNotDownloaded_WithoutHashing()
    {
        using var target = new TempDir();
        using var index = TargetIndex.Open(target.Path);
        var item = Items.Photo("IMG_1.HEIC", T);
        index.TryAddFile(Indexed("other", item.File.Size, @"C:\Elsewhere\a.heic", T));
        var hasher = new FakeHasher(_ => "x");

        var plan = Plan(target, index, hasher, Grouping(Event(T, item)),
            attributes: _ => FileAttributes.Archive | (FileAttributes)0x400000);

        Assert.Empty(plan.Jobs);
        Assert.Empty(hasher.Calls);
        Assert.Equal([(item.File.Path, SkipReason.NotDownloaded)], plan.Skipped);
    }

    [Fact]
    public void SameSizeDifferentHash_IsPlanned()
    {
        using var target = new TempDir();
        using var index = TargetIndex.Open(target.Path);
        var item = Items.Photo("IMG_1.HEIC", T);
        index.TryAddFile(Indexed("other", item.File.Size, @"C:\Elsewhere\a.heic", T));

        var plan = Plan(target, index, new FakeHasher(_ => "mine"), Grouping(Event(T, item)));

        var job = Assert.Single(plan.Jobs);
        Assert.Equal(Folder + "/IMG_1.HEIC", job.TargetRelative);
        Assert.Equal(item.File.Size, plan.Bytes);
        Assert.Equal(plan.Bytes, plan.RequiredFreeBytes);
    }

    [Fact]
    public void NameClash_DifferentContent_GetsSuffix()
    {
        using var target = new TempDir();
        using var index = TargetIndex.Open(target.Path);
        var dir = Path.Combine(target.Path, "2026", "2026-06 X");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "IMG_1.HEIC"), "x");
        var item = Items.Photo("IMG_1.HEIC", T);

        var plan = Plan(target, index, new FakeHasher(_ => "h"), Grouping(Event(T, item)));

        Assert.Equal(Folder + "/IMG_1 (2).HEIC", Assert.Single(plan.Jobs).TargetRelative);
    }

    [Fact]
    public void NameClash_WithinPlan_CaseInsensitive_GetsIncreasingSuffix()
    {
        using var target = new TempDir();
        using var index = TargetIndex.Open(target.Path);
        var a = Items.Photo("IMG_1.HEIC", T, directory: @"C:\A");
        var b = Items.Photo("img_1.heic", T.AddMinutes(1), directory: @"C:\B");
        var c = Items.Photo("IMG_1.HEIC", T.AddMinutes(2), directory: @"C:\C");

        var plan = Plan(target, index, new FakeHasher(p => p), Grouping(Event(T, a, b, c)));

        Assert.Equal(
            [Folder + "/IMG_1.HEIC", Folder + "/img_1 (2).heic", Folder + "/IMG_1 (3).HEIC"],
            plan.Jobs.Select(j => j.TargetRelative));
    }

    [Fact]
    public void Cap_StopsBeforeExceeding_KeepsPairsWhole()
    {
        using var target = new TempDir();
        using var index = TargetIndex.Open(target.Path);
        var single = Items.Photo("A.JPG", T, size: 60);
        var photo = Items.Photo("IMG_2.HEIC", T.AddHours(1), size: 30);
        var video = Items.Video("IMG_2.MOV", T.AddHours(1), size: 30);
        var later = Items.Photo("Z.JPG", T.AddHours(2), size: 10);

        var plan = Plan(target, index, new FakeHasher(p => p), Grouping(Event(T, single, photo, video, later)), cap: 100);

        Assert.Equal([single.File.Path], plan.Jobs.Select(j => j.SourcePath));
        Assert.Equal(60, plan.Bytes);
        Assert.True(plan.CapReached);
        Assert.Equal(
            [(photo.File.Path, SkipReason.OverCap), (video.File.Path, SkipReason.OverCap), (later.File.Path, SkipReason.OverCap)],
            plan.Skipped.OrderBy(s => s.Path, StringComparer.Ordinal));
    }

    [Fact]
    public void Cap_SameNameDaysApart_AreSeparateUnits()
    {
        using var target = new TempDir();
        using var index = TargetIndex.Open(target.Path);
        var first = Items.Photo("IMG_3.HEIC", T, size: 60);
        var later = Items.Photo("IMG_3.JPG", T.AddDays(1), size: 60);

        var plan = Plan(target, index, new FakeHasher(p => p), Grouping(Event(T, first, later)), cap: 100);

        Assert.Equal([first.File.Path], plan.Jobs.Select(j => j.SourcePath));
        Assert.Equal([(later.File.Path, SkipReason.OverCap)], plan.Skipped);
    }

    [Fact]
    public void AlreadyPresentPairMember_DoesNotCountTowardCap_AndRestOfUnitIsPlanned()
    {
        using var target = new TempDir();
        using var index = TargetIndex.Open(target.Path);
        var photo = Items.Photo("IMG_2.HEIC", T, size: 90);
        var video = Items.Video("IMG_2.MOV", T, size: 50);
        index.TryAddFile(Indexed("h", 90, photo.File.Path, photo.File.LastWriteTimeUtc));

        var plan = Plan(target, index, new FakeHasher(p => p), Grouping(Event(T, photo, video)), cap: 60);

        Assert.Equal([video.File.Path], plan.Jobs.Select(j => j.SourcePath));
        Assert.False(plan.CapReached);
        Assert.Equal([(photo.File.Path, SkipReason.AlreadyPresent)], plan.Skipped);
    }

    [Fact]
    public void NotDownloaded_ListedAsSkipped()
    {
        using var target = new TempDir();
        using var index = TargetIndex.Open(target.Path);

        var plan = Plan(target, index, new FakeHasher(p => p), Grouping(), notDownloaded: [@"C:\Source\cloud.HEIC"]);

        Assert.Empty(plan.Jobs);
        Assert.Equal([(@"C:\Source\cloud.HEIC", SkipReason.NotDownloaded)], plan.Skipped);
    }

    [Fact]
    public void Units_OrderedByEventStart_AndScreenshotsByDate()
    {
        using var target = new TempDir();
        using var index = TargetIndex.Open(target.Path);
        var late = Items.Photo("L.JPG", T.AddDays(5));
        var early = Items.Photo("E.JPG", T);
        var shot = Items.Screenshot("S.PNG", T.AddDays(2));
        var grouping = new GroupingResult(
            [Event(T.AddDays(5), late), Event(T, early)],
            new Dictionary<int, List<MediaItem>> { [2026] = [shot] });

        var plan = Plan(target, index, new FakeHasher(p => p), grouping);

        Assert.Equal([early.File.Path, shot.File.Path, late.File.Path], plan.Jobs.Select(j => j.SourcePath));
        var screenshotJob = plan.Jobs[1];
        Assert.Equal("Screenshots/2026", screenshotJob.Folder);
        Assert.Equal("Screenshots/2026/S.PNG", screenshotJob.TargetRelative);
        Assert.Null(screenshotJob.EventId);
    }

    [Fact]
    public void Sha256FileHasher_LowerCaseHex_ReadsSharedFile()
    {
        using var dir = new TempDir();
        var path = Path.Combine(dir.Path, "f.bin");
        File.WriteAllBytes(path, "abc"u8.ToArray());
        using var writer = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);

        var hash = new Sha256FileHasher().Hash(path, CancellationToken.None);

        Assert.Equal("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", hash);
    }

    [Fact]
    public void Sha256FileHasher_Cancelled_Throws()
    {
        using var dir = new TempDir();
        var path = Path.Combine(dir.Path, "f.bin");
        File.WriteAllBytes(path, new byte[10]);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.Throws<OperationCanceledException>(() => new Sha256FileHasher().Hash(path, cts.Token));
    }
}
