using Shoebox.Core.Index;
using Shoebox.Core.Model;
using Shoebox.Core.Tests.TestSupport;

namespace Shoebox.Core.Tests.Index;

public class TargetIndexTests
{
    private static readonly DateTime Written = new(2024, 5, 1, 10, 0, 0, DateTimeKind.Utc);

    private static IndexedFile File(string hash, string rel, long size = 10, Guid? eventId = null) =>
        new(hash, size, rel, @"C:\src\" + rel.Replace('/', '_'), size + 1, Written, eventId);

    [Fact]
    public void AddAndFindByHash()
    {
        using var dir = new TempDir();
        using var index = TargetIndex.Open(dir.Path);
        var id = Guid.NewGuid();
        Assert.True(index.TryAddFile(File("h1", "2024/2024-05 Paris, France/a.jpg", 10, id)));

        var found = index.FindByHash("h1");

        Assert.NotNull(found);
        Assert.Equal("2024/2024-05 Paris, France/a.jpg", found.RelativePath);
        Assert.Equal(10, found.Size);
        Assert.Equal(11, found.SourceSize);
        Assert.Equal(Written, found.SourceWriteUtc);
        Assert.Equal(DateTimeKind.Utc, found.SourceWriteUtc.Kind);
        Assert.Equal(id, found.EventId);
        Assert.True(index.HasSize(10));
        Assert.False(index.HasSize(99));
        Assert.Null(index.FindByHash("nope"));
    }

    [Fact]
    public void OpenExisting_NoIndex_ThrowsAndCreatesNothing()
    {
        using var dir = new TempDir();

        var e = Assert.Throws<InvalidOperationException>(() => TargetIndex.OpenExisting(dir.Path));

        Assert.Equal("This folder has no Shoebox backup to verify.", e.Message);
        Assert.Empty(Directory.GetFileSystemEntries(dir.Path));
    }

    [Fact]
    public void OpenExisting_ReadsRowsWrittenByOpen()
    {
        using var dir = new TempDir();
        using (var created = TargetIndex.Open(dir.Path))
            created.TryAddFile(File("h1", "a/a.jpg"));

        using var index = TargetIndex.OpenExisting(dir.Path);

        Assert.Equal("a/a.jpg", Assert.Single(index.Files()).RelativePath);
    }

    [Fact]
    public void Files_ListsEveryRow()
    {
        using var dir = new TempDir();
        using var index = TargetIndex.Open(dir.Path);
        index.TryAddFile(File("h2", "b/b.jpg"));
        index.TryAddFile(File("h1", "a/a.jpg"));

        Assert.Equal(["a/a.jpg", "b/b.jpg"], index.Files().Select(f => f.RelativePath));
    }

    [Fact]
    public void TryAddFile_DuplicateHash_False()
    {
        using var dir = new TempDir();
        using var index = TargetIndex.Open(dir.Path);
        Assert.True(index.TryAddFile(File("h1", "a/a.jpg")));
        Assert.False(index.TryAddFile(File("h1", "b/b.jpg")));
    }

    [Fact]
    public void TryAddFile_DuplicateRelativePath_False()
    {
        using var dir = new TempDir();
        using var index = TargetIndex.Open(dir.Path);
        Assert.True(index.TryAddFile(File("h1", "a/a.jpg")));
        Assert.False(index.TryAddFile(File("h2", "a/a.jpg")));
    }

    [Fact]
    public void Remove_DeletesOnlyThatRow()
    {
        using var dir = new TempDir();
        using var index = TargetIndex.Open(dir.Path);
        index.TryAddFile(File("h1", "a/a.jpg"));
        index.TryAddFile(File("h2", "a/b.jpg"));

        index.Remove("a/a.jpg");

        Assert.Null(index.FindByHash("h1"));
        Assert.NotNull(index.FindByHash("h2"));
        Assert.True(index.TryAddFile(File("h1", "a/a.jpg")));
    }

    [Fact]
    public void TryAddFile_SameHashFromTwoThreads_OneWins()
    {
        using var dir = new TempDir();
        using var index = TargetIndex.Open(dir.Path);
        var results = new bool[2];
        var gate = new Barrier(2);
        var threads = Enumerable.Range(0, 2).Select(i => new Thread(() =>
        {
            gate.SignalAndWait();
            results[i] = index.TryAddFile(File("same", $"t{i}/x.jpg"));
        })).ToList();
        threads.ForEach(t => t.Start());
        threads.ForEach(t => t.Join());

        Assert.Single(results, r => r);
    }

    [Fact]
    public void TryGetBySource_MatchesSizeAndTime()
    {
        using var dir = new TempDir();
        using var index = TargetIndex.Open(dir.Path);
        var f = File("h1", "a/a.jpg");
        index.TryAddFile(f);

        Assert.True(index.TryGetBySource(f.SourcePath, f.SourceSize, Written, out var hit));
        Assert.Equal("h1", hit.Hash);
        Assert.False(index.TryGetBySource(f.SourcePath, f.SourceSize + 1, Written, out _));
        Assert.False(index.TryGetBySource(f.SourcePath, f.SourceSize, Written.AddSeconds(1), out _));
        Assert.False(index.TryGetBySource(@"C:\other.jpg", f.SourceSize, Written, out _));
    }

    [Fact]
    public void TryGetBySource_IgnoresPathCase()
    {
        using var dir = new TempDir();
        using var index = TargetIndex.Open(dir.Path);
        index.TryAddFile(new IndexedFile("h1", 10, "a/a.jpg", @"C:\Pictures\IMG_0001.HEIC", 10, Written, null));

        Assert.True(index.TryGetBySource(@"c:\pictures\img_0001.heic", 10, Written, out var hit));
        Assert.Equal("h1", hit.Hash);
    }

    [Fact]
    public void Assignments_IgnorePathCase()
    {
        using var dir = new TempDir();
        using var index = TargetIndex.Open(dir.Path);
        index.SaveAssignments([(@"C:\Pictures\IMG_0001.HEIC", "F1")]);
        index.SaveAssignments([(@"c:\pictures\img_0001.heic", "F2")]);

        var map = index.AssignedFolders();

        Assert.Equal("F2", Assert.Single(map).Value);
        Assert.Equal("F2", map[@"C:\PICTURES\IMG_0001.HEIC"]);
    }

    [Fact]
    public void Events_RoundTrip()
    {
        using var dir = new TempDir();
        var withPlace = new PhotoEvent
        {
            Start = new DateTime(2024, 5, 1, 9, 30, 0, DateTimeKind.Unspecified),
            End = new DateTime(2024, 5, 3, 18, 0, 0, DateTimeKind.Unspecified),
            Centroid = new GeoPoint(48.8566, 2.3522),
            Folder = "2024/2024-05 Paris, France",
        };
        var noPlace = new PhotoEvent
        {
            Start = new DateTime(2024, 6, 1, 8, 0, 0, DateTimeKind.Local),
            End = new DateTime(2024, 6, 1, 9, 0, 0, DateTimeKind.Local),
            Folder = "2024/2024-06 Unknown",
        };
        using (var index = TargetIndex.Open(dir.Path))
            index.UpsertEvents([withPlace, noPlace]);

        using var reopened = TargetIndex.Open(dir.Path);
        var events = reopened.Events().ToDictionary(e => e.Id);

        Assert.Equal(2, events.Count);
        var a = events[withPlace.Id];
        Assert.Equal(withPlace.Folder, a.Folder);
        Assert.Equal(withPlace.Start, a.Start);
        Assert.Equal(withPlace.End, a.End);
        Assert.Equal(DateTimeKind.Unspecified, a.Start.Kind);
        Assert.Equal(withPlace.Centroid, a.Centroid);
        var b = events[noPlace.Id];
        Assert.Null(b.Centroid);
        Assert.Equal(DateTimeKind.Local, b.Start.Kind);
        Assert.Equal(noPlace.Start, b.Start);
    }

    [Fact]
    public void UpsertEvents_UpdatesExisting()
    {
        using var dir = new TempDir();
        using var index = TargetIndex.Open(dir.Path);
        var ev = new PhotoEvent { Start = DateTime.Today, End = DateTime.Today, Folder = "old" };
        index.UpsertEvents([ev]);
        ev.Folder = "new";
        ev.Centroid = new GeoPoint(1, 2);
        index.UpsertEvents([ev]);

        var stored = Assert.Single(index.Events());
        Assert.Equal("new", stored.Folder);
        Assert.Equal(new GeoPoint(1, 2), stored.Centroid);
    }

    [Fact]
    public void Assignments_RoundTrip()
    {
        using var dir = new TempDir();
        using (var index = TargetIndex.Open(dir.Path))
        {
            index.SaveAssignments([("C:\a.jpg", "F1"), ("C:\b.jpg", "F2")]);
            index.SaveAssignments([("C:\a.jpg", "F3")]);
        }

        using var reopened = TargetIndex.Open(dir.Path);
        var map = reopened.AssignedFolders();

        Assert.Equal(2, map.Count);
        Assert.Equal("F3", map["C:\a.jpg"]);
        Assert.Equal("F2", map["C:\b.jpg"]);
    }

    [Fact]
    public void Reconcile_DropsMissingAndResized()
    {
        using var dir = new TempDir();
        var missing = "2024/e/missing.jpg";
        var resized = "2024/e/resized.jpg";
        var intact = "2024/e/intact.jpg";
        Directory.CreateDirectory(Path.Combine(dir.Path, "2024", "e"));
        foreach (var rel in new[] { resized, intact })
            System.IO.File.WriteAllBytes(Path.Combine(dir.Path, rel.Replace('/', Path.DirectorySeparatorChar)), new byte[10]);

        using var index = TargetIndex.Open(dir.Path);
        index.TryAddFile(File("hm", missing));
        index.TryAddFile(File("hr", resized));
        index.TryAddFile(File("hi", intact));
        using (var s = System.IO.File.Open(Path.Combine(dir.Path, "2024", "e", "resized.jpg"), FileMode.Append))
            s.Write(new byte[5]);

        var removed = index.Reconcile(dir.Path);

        Assert.Equal(["hm", "hr"], removed.Select(r => r.Hash).Order().ToArray());
        Assert.Null(index.FindByHash("hm"));
        Assert.Null(index.FindByHash("hr"));
        Assert.NotNull(index.FindByHash("hi"));
        Assert.Equal([missing, resized], index.Dropped().Select(d => d.RelativePath).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Drop_MovesRowToDropped_UntilCleared()
    {
        using var dir = new TempDir();
        var kept = File("h1", "a/a.jpg");
        var lost = File("h2", "a/b.jpg");
        using (var index = TargetIndex.Open(dir.Path))
        {
            index.TryAddFile(kept);
            index.TryAddFile(lost);
            index.Drop(lost);
        }

        using var reopened = TargetIndex.Open(dir.Path);
        Assert.Null(reopened.FindByHash("h2"));
        Assert.Equal(lost, Assert.Single(reopened.Dropped()));

        reopened.ClearDropped(["a/b.jpg"]);

        Assert.Empty(reopened.Dropped());
        Assert.NotNull(reopened.FindByHash("h1"));
    }
}
