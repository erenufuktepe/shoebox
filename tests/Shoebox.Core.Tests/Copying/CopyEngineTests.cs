using System.Security.Cryptography;
using Microsoft.Data.Sqlite;
using Shoebox.Core.Copying;
using Shoebox.Core.Index;
using Shoebox.Core.Options;
using Shoebox.Core.Planning;
using Shoebox.Core.Tests.TestSupport;

namespace Shoebox.Core.Tests.Copying;

public class CopyEngineTests
{
    private const string Folder = "2024/2024-05 Paris, France";
    private static readonly DateTime Created = new(2024, 5, 1, 8, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Written = new(2024, 5, 2, 9, 30, 0, DateTimeKind.Utc);
    private static readonly Guid EventId = Guid.NewGuid();

    [Fact]
    public async Task Copy_VerifiesAndPreservesTimes()
    {
        using var f = new Fixture();
        var bytes = Bytes(1, 300_000);
        var job = f.Job(f.AddSource("IMG_0001.HEIC", bytes));
        var progress = new RecordingProgress();

        var results = await f.Engine().RunAsync(f.Plan(job), f.TargetRoot, progress, CancellationToken.None);

        var result = Assert.Single(results);
        Assert.Equal(CopyOutcome.Copied, result.Outcome);
        Assert.Equal(job, result.Job);
        Assert.Equal(Hash(bytes), result.Hash);
        var target = f.TargetPath(job);
        Assert.Equal(bytes, File.ReadAllBytes(target));
        Assert.Equal(Created, File.GetCreationTimeUtc(target));
        Assert.Equal(Written, File.GetLastWriteTimeUtc(target));
        var indexed = f.Index.FindByHash(Hash(bytes));
        Assert.NotNull(indexed);
        Assert.Equal(job.TargetRelative, indexed.RelativePath);
        Assert.Equal(job.SourcePath, indexed.SourcePath);
        Assert.Equal(bytes.Length, indexed.Size);
        Assert.Equal(bytes.Length, indexed.SourceSize);
        Assert.Equal(Written, indexed.SourceWriteUtc);
        Assert.Equal(EventId, indexed.EventId);
        Assert.Empty(f.Partials());
        var last = progress.Reports[^1];
        Assert.Equal((1, 1, bytes.Length, bytes.Length), (last.FilesDone, last.FilesTotal, last.BytesDone, last.BytesTotal));
    }

    [Fact]
    public async Task Results_FollowPlanOrder()
    {
        using var f = new Fixture();
        var jobs = Enumerable.Range(0, 6)
            .Select(i => f.Job(f.AddSource($"IMG_{i:0000}.JPG", Bytes(i + 10, 50_000 * (6 - i)))))
            .ToArray();

        var results = await f.Engine().RunAsync(f.Plan(jobs), f.TargetRoot, new RecordingProgress(), CancellationToken.None);

        Assert.Equal(jobs, results.Select(r => r.Job));
        Assert.All(results, r => Assert.Equal(CopyOutcome.Copied, r.Outcome));
    }

    [Fact]
    public async Task IdenticalSources_CopiedOnce()
    {
        using var f = new Fixture();
        var bytes = Bytes(2, 200_000);
        var a = f.Job(f.AddSource("IMG_1199.HEIC", bytes));
        var b = f.Job(f.AddSource("IMG_1199(1).HEIC", bytes));

        var results = await f.Engine().RunAsync(f.Plan(a, b), f.TargetRoot, new RecordingProgress(), CancellationToken.None);

        Assert.Single(results, r => r.Outcome == CopyOutcome.Copied);
        var duplicate = Assert.Single(results, r => r.Outcome == CopyOutcome.Duplicate);
        Assert.Equal(Hash(bytes), duplicate.Hash);
        Assert.Single(f.FinalFiles());
        Assert.Empty(f.Partials());
        f.AssertDuplicatesAreOnDisk(results);
    }

    [Fact]
    public async Task IdenticalSources_FirstMoveFails_NoDuplicateWithoutFileOnDisk()
    {
        for (var round = 0; round < 20; round++)
        {
            using var f = new Fixture();
            var bytes = Bytes(40 + round, 50_000);
            var blocked = f.Job(f.AddSource("IMG_1199.HEIC", bytes));
            var twin = f.Job(f.AddSource("IMG_1199(1).HEIC", bytes));
            var occupied = f.TargetPath(blocked);
            Directory.CreateDirectory(Path.GetDirectoryName(occupied)!);
            File.WriteAllText(occupied, "someone else's file");

            var results = await f.Engine().RunAsync(f.Plan(blocked, twin), f.TargetRoot, new RecordingProgress(), CancellationToken.None);

            Assert.NotEqual(CopyOutcome.Copied, results[0].Outcome);
            Assert.Equal(CopyOutcome.Copied, results[1].Outcome);
            Assert.Equal(bytes, File.ReadAllBytes(f.TargetPath(twin)));
            Assert.Equal("someone else's file", File.ReadAllText(occupied));
            f.AssertDuplicatesAreOnDisk(results);
            Assert.Empty(f.Partials());
        }
    }

    [Fact]
    public async Task IndexWriteFails_StopsRun_AndLeavesNoPartial()
    {
        using var f = new Fixture();
        var a = f.Job(f.AddSource("a.jpg", Bytes(50, 1000)));
        var b = f.Job(f.AddSource("b.jpg", Bytes(51, 1000)));
        var failing = new FailingIndex(f.Index) { FailAdd = true };

        var results = await f.Engine(parallel: 1, index: failing)
            .RunAsync(f.Plan(a, b), f.TargetRoot, new RecordingProgress(), CancellationToken.None);

        Assert.All(results, r => Assert.Equal(CopyOutcome.Failed, r.Outcome));
        Assert.All(results, r => Assert.Contains("disk I/O error", r.Error));
        Assert.Equal(1, failing.AddCalls);
        Assert.Empty(f.FinalFiles());
        Assert.Empty(f.Partials());
    }

    [Fact]
    public async Task MoveAndRemoveBothFail_StopsRun_WithMoveError_AndLeavesNoPartial()
    {
        using var f = new Fixture();
        var bytes = Bytes(52, 1000);
        var blocked = f.Job(f.AddSource("IMG_0009.HEIC", bytes));
        var twin = f.Job(f.AddSource("IMG_0009(1).HEIC", bytes));
        var occupied = f.TargetPath(blocked);
        Directory.CreateDirectory(Path.GetDirectoryName(occupied)!);
        File.WriteAllText(occupied, "someone else's file");
        var failing = new FailingIndex(f.Index) { FailRemove = true };

        var results = await f.Engine(parallel: 1, index: failing)
            .RunAsync(f.Plan(blocked, twin), f.TargetRoot, new RecordingProgress(), CancellationToken.None);

        Assert.All(results, r => Assert.Equal(CopyOutcome.Failed, r.Outcome));
        var error = results[0].Error;
        Assert.Contains("already exists", error);
        Assert.Contains("could not undo the index row", error);
        Assert.Equal(error, results[1].Error);
        Assert.Equal(1, failing.AddCalls);
        Assert.Equal("someone else's file", File.ReadAllText(occupied));
        Assert.False(File.Exists(f.TargetPath(twin)));
        Assert.Empty(f.Partials());
    }

    [Theory]
    [InlineData(unchecked((int)0x80070027))]
    [InlineData(unchecked((int)0x80070015))]
    [InlineData(unchecked((int)0x80070037))]
    [InlineData(unchecked((int)0x8007048F))]
    [InlineData(unchecked((int)0x8007045D))]
    [InlineData(unchecked((int)0x800701B1))]
    public async Task DeviceErrors_StopRun(int hresult)
    {
        using var f = new Fixture();
        var a = f.Job(f.AddSource("a.jpg", Bytes(60, 1000)));
        var b = f.Job(f.AddSource("b.jpg", Bytes(61, 1000)));
        var engine = f.Engine(parallel: 1, createTarget: p => Path.GetFileName(p).StartsWith("a.jpg", StringComparison.Ordinal)
            ? throw new IOException("device gone", hresult)
            : CreateTarget(p));

        var results = await engine.RunAsync(f.Plan(a, b), f.TargetRoot, new RecordingProgress(), CancellationToken.None);

        Assert.All(results, r => Assert.Equal(CopyOutcome.Failed, r.Outcome));
        Assert.All(results, r => Assert.Equal("device gone", r.Error));
        Assert.Empty(f.FinalFiles());
    }

    [Fact]
    public async Task RelativePathAlreadyIndexed_FailsInsteadOfDuplicate()
    {
        using var f = new Fixture();
        var job = f.Job(f.AddSource("IMG_0002.HEIC", Bytes(3, 1000)));
        f.Index.TryAddFile(new IndexedFile("other-hash", 5, job.TargetRelative, @"C:\elsewhere.jpg", 5, Written, null));

        var result = Assert.Single(
            await f.Engine().RunAsync(f.Plan(job), f.TargetRoot, new RecordingProgress(), CancellationToken.None));

        Assert.Equal(CopyOutcome.Failed, result.Outcome);
        Assert.Contains(job.TargetRelative, result.Error);
        Assert.Empty(f.FinalFiles());
        Assert.Empty(f.Partials());
    }

    [Fact]
    public async Task SourceChangedDuringCopy_Fails_AndRunContinues()
    {
        using var f = new Fixture();
        var changing = f.Job(f.AddSource("IMG_0003.HEIC", Bytes(4, 100_000)));
        var steady = f.Job(f.AddSource("IMG_0004.HEIC", Bytes(5, 100_000)));
        var engine = f.Engine(openSource: p => p == changing.SourcePath
            ? new HookedReadStream(OpenSource(p), () => File.AppendAllBytes(p, [1, 2, 3]))
            : OpenSource(p));

        var results = await engine.RunAsync(f.Plan(changing, steady), f.TargetRoot, new RecordingProgress(), CancellationToken.None);

        Assert.Equal(CopyOutcome.Failed, results[0].Outcome);
        Assert.NotNull(results[0].Error);
        Assert.Equal(CopyOutcome.Copied, results[1].Outcome);
        Assert.False(File.Exists(f.TargetPath(changing)));
        Assert.True(File.Exists(f.TargetPath(steady)));
        Assert.Empty(f.Partials());
    }

    [Fact]
    public async Task WrittenBytesDifferOnDrive_Fails_WithoutFinalPartialOrIndexRow()
    {
        using var f = new Fixture();
        var bytes = Bytes(70, 100_000);
        var job = f.Job(f.AddSource("IMG_0010.HEIC", bytes));
        var engine = f.Engine(createTarget: p => new FlippingWriteStream(CreateTarget(p)));

        var result = Assert.Single(
            await engine.RunAsync(f.Plan(job), f.TargetRoot, new RecordingProgress(), CancellationToken.None));

        Assert.Equal(CopyOutcome.Failed, result.Outcome);
        Assert.Empty(f.FinalFiles());
        Assert.Empty(f.Partials());
        Assert.Null(f.Index.FindByHash(Hash(bytes)));
        Assert.Empty(f.Index.Files());
    }

    [Fact]
    public async Task SourceChangedOnce_RetriesAndCopies()
    {
        using var f = new Fixture();
        var job = f.Job(f.AddSource("IMG_0005.HEIC", Bytes(6, 100_000)));
        var opens = 0;
        var engine = f.Engine(openSource: p => Interlocked.Increment(ref opens) == 1
            ? new HookedReadStream(OpenSource(p), () => File.AppendAllBytes(p, [9]))
            : OpenSource(p));

        var result = Assert.Single(
            await engine.RunAsync(f.Plan(job), f.TargetRoot, new RecordingProgress(), CancellationToken.None));

        Assert.Equal(CopyOutcome.Copied, result.Outcome);
        Assert.Equal(2, opens);
        Assert.Equal(File.ReadAllBytes(job.SourcePath), File.ReadAllBytes(f.TargetPath(job)));
        Assert.Empty(f.Partials());
    }

    [Fact]
    public async Task SourceDeleted_BeforeCopy_Fails()
    {
        using var f = new Fixture();
        var gone = f.Job(f.AddSource("IMG_0006.HEIC", Bytes(7, 1000)));
        var kept = f.Job(f.AddSource("IMG_0007.HEIC", Bytes(8, 1000)));
        File.Delete(gone.SourcePath);

        var results = await f.Engine().RunAsync(f.Plan(gone, kept), f.TargetRoot, new RecordingProgress(), CancellationToken.None);

        Assert.Equal(CopyOutcome.Failed, results[0].Outcome);
        Assert.Equal($"Source file is missing: {gone.SourcePath}", results[0].Error);
        Assert.Equal(CopyOutcome.Copied, results[1].Outcome);
        Assert.Empty(f.Partials());
    }

    [Fact]
    public async Task SourceBackInTheCloud_Fails_AndRunContinues()
    {
        using var f = new Fixture();
        var cloud = f.Job(f.AddSource("IMG_0011.HEIC", Bytes(71, 1000)));
        var kept = f.Job(f.AddSource("IMG_0012.HEIC", Bytes(72, 1000)));
        File.SetAttributes(cloud.SourcePath, FileAttributes.Offline);
        var opened = new List<string>();
        var engine = f.Engine(parallel: 1, openSource: p =>
        {
            opened.Add(p);
            return OpenSource(p);
        });

        var results = await engine.RunAsync(f.Plan(cloud, kept), f.TargetRoot, new RecordingProgress(), CancellationToken.None);

        Assert.Equal(CopyOutcome.Failed, results[0].Outcome);
        Assert.Equal("File is no longer downloaded on this PC", results[0].Error);
        Assert.Equal(CopyOutcome.Copied, results[1].Outcome);
        Assert.Equal([kept.SourcePath], opened);
        Assert.Empty(f.Partials());
    }

    [Fact]
    public async Task MoveFails_RemovesIndexRow_AndKeepsExistingFile()
    {
        using var f = new Fixture();
        var bytes = Bytes(9, 1000);
        var job = f.Job(f.AddSource("IMG_0008.HEIC", bytes));
        var existing = f.TargetPath(job);
        Directory.CreateDirectory(Path.GetDirectoryName(existing)!);
        File.WriteAllText(existing, "someone else's file");

        var result = Assert.Single(
            await f.Engine().RunAsync(f.Plan(job), f.TargetRoot, new RecordingProgress(), CancellationToken.None));

        Assert.Equal(CopyOutcome.Failed, result.Outcome);
        Assert.Null(f.Index.FindByHash(Hash(bytes)));
        Assert.Equal("someone else's file", File.ReadAllText(existing));
        Assert.Empty(f.Partials());
    }

    [Fact]
    public async Task Cancel_LeavesNoFinalPartialName_AndCleanRemovesPartials()
    {
        using var f = new Fixture();
        var jobs = Enumerable.Range(0, 6)
            .Select(i => f.Job(f.AddSource($"IMG_1{i:000}.HEIC", Bytes(20 + i, 256_000))))
            .ToArray();
        using var cts = new CancellationTokenSource();
        var opens = 0;
        var engine = f.Engine(openSource: p =>
        {
            if (Interlocked.Increment(ref opens) == 3) cts.Cancel();
            return OpenSource(p);
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => engine.RunAsync(f.Plan(jobs), f.TargetRoot, new RecordingProgress(), cts.Token));

        var finals = f.FinalFiles();
        Assert.True(finals.Count < jobs.Length);
        foreach (var path in finals)
        {
            var indexed = f.Index.FindByHash(Hash(File.ReadAllBytes(path)));
            Assert.NotNull(indexed);
            Assert.Equal(f.TargetPath(indexed.RelativePath), path);
        }
        Assert.Empty(f.Partials());

        var stale = Path.Combine(f.TargetRoot, "2024", "2024-05 Paris, France", "IMG_9999.HEIC.shoebox-partial");
        var keep = Path.Combine(f.TargetRoot, "2024", "keep.jpg");
        var inIndexDir = Path.Combine(f.TargetRoot, ".shoebox", "x.shoebox-partial");
        foreach (var path in new[] { stale, keep, inIndexDir })
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, [1]);
        }

        Assert.Equal(1, CopyEngine.CleanPartials(f.TargetRoot));
        Assert.False(File.Exists(stale));
        Assert.True(File.Exists(keep));
        Assert.True(File.Exists(inIndexDir));
        Assert.True(File.Exists(Path.Combine(f.TargetRoot, ".shoebox", "index.db")));
        Assert.Equal(finals.Count, f.FinalFiles().Count - 1);
    }

    [Fact]
    public void CleanPartials_MissingRoot_ReturnsZero()
    {
        using var dir = new TempDir();
        Assert.Equal(0, CopyEngine.CleanPartials(Path.Combine(dir.Path, "nope")));
    }

    [Fact]
    public async Task DiskFull_StopsRun()
    {
        using var f = new Fixture();
        var a = f.Job(f.AddSource("a.jpg", Bytes(30, 1000)));
        var b = f.Job(f.AddSource("b.jpg", Bytes(31, 1000)));
        var c = f.Job(f.AddSource("c.jpg", Bytes(32, 1000)));
        var engine = f.Engine(parallel: 1, createTarget: p => Path.GetFileName(p).StartsWith("b.jpg", StringComparison.Ordinal)
            ? throw new IOException("There is not enough space on the disk.", unchecked((int)0x80070070))
            : CreateTarget(p));

        var results = await engine.RunAsync(f.Plan(a, b, c), f.TargetRoot, new RecordingProgress(), CancellationToken.None);

        Assert.Equal([CopyOutcome.Copied, CopyOutcome.Failed, CopyOutcome.Failed], results.Select(r => r.Outcome));
        Assert.All(results.Skip(1), r => Assert.Equal("There is not enough space on the disk.", r.Error));
        Assert.NotNull(f.Index.FindByHash(Hash(File.ReadAllBytes(a.SourcePath))));
        Assert.Null(f.Index.FindByHash(Hash(File.ReadAllBytes(b.SourcePath))));
        Assert.Null(f.Index.FindByHash(Hash(File.ReadAllBytes(c.SourcePath))));
        Assert.Equal([f.TargetPath(a)], f.FinalFiles());
        Assert.Empty(f.Partials());
    }

    [Fact]
    public async Task TargetRootGone_StopsRun()
    {
        using var f = new Fixture();
        var a = f.Job(f.AddSource("a.jpg", Bytes(33, 1000)));
        var b = f.Job(f.AddSource("b.jpg", Bytes(34, 1000)));
        var missingRoot = Path.Combine(f.TargetRoot, "unplugged");

        var results = await f.Engine().RunAsync(f.Plan(a, b), missingRoot, new RecordingProgress(), CancellationToken.None);

        Assert.All(results, r => Assert.Equal(CopyOutcome.Failed, r.Outcome));
        Assert.All(results, r => Assert.Contains(missingRoot, r.Error));
        Assert.False(Directory.Exists(missingRoot));
    }

    private static byte[] Bytes(int seed, int length)
    {
        var bytes = new byte[length];
        new Random(seed).NextBytes(bytes);
        return bytes;
    }

    private static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    private static Stream OpenSource(string path) =>
        new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

    private static Stream CreateTarget(string path) =>
        new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);

    private sealed class Fixture : IDisposable
    {
        private readonly TempDir _source = new();
        private readonly TempDir _target = new();

        public Fixture() => Index = TargetIndex.Open(_target.Path);

        public TargetIndex Index { get; }

        public string TargetRoot => _target.Path;

        public string AddSource(string name, byte[] bytes)
        {
            var path = Path.Combine(_source.Path, name);
            File.WriteAllBytes(path, bytes);
            File.SetCreationTimeUtc(path, Created);
            File.SetLastWriteTimeUtc(path, Written);
            return path;
        }

        public CopyJob Job(string sourcePath) =>
            new(sourcePath, $"{Folder}/{Path.GetFileName(sourcePath)}", new FileInfo(sourcePath).Length, Folder, EventId);

        public CopyPlan Plan(params CopyJob[] jobs)
        {
            var bytes = jobs.Sum(j => j.Size);
            return new CopyPlan(jobs, bytes, false, [], bytes);
        }

        public CopyEngine Engine(
            int parallel = 2,
            Func<string, Stream>? openSource = null,
            Func<string, Stream>? createTarget = null,
            ICopyIndex? index = null) =>
            new(index ?? Index, new ShoeboxOptions(ParallelCopies: parallel), openSource ?? OpenSource, createTarget ?? CreateTarget);

        public void AssertDuplicatesAreOnDisk(IEnumerable<CopyResult> results)
        {
            foreach (var duplicate in results.Where(r => r.Outcome == CopyOutcome.Duplicate))
            {
                var indexed = Index.FindByHash(duplicate.Hash!);
                Assert.NotNull(indexed);
                var path = TargetPath(indexed.RelativePath);
                Assert.True(File.Exists(path));
                Assert.Equal(duplicate.Hash, Hash(File.ReadAllBytes(path)));
            }
        }

        public string TargetPath(CopyJob job) => TargetPath(job.TargetRelative);

        public string TargetPath(string relative) =>
            Path.Combine(TargetRoot, relative.Replace('/', Path.DirectorySeparatorChar));

        public string[] Partials() =>
            Directory.GetFiles(TargetRoot, "*.shoebox-partial", SearchOption.AllDirectories);

        public List<string> FinalFiles() =>
            Directory.GetFiles(TargetRoot, "*", SearchOption.AllDirectories)
                .Where(p => !p.StartsWith(Path.Combine(TargetRoot, ".shoebox"), StringComparison.OrdinalIgnoreCase))
                .Where(p => !p.EndsWith(".shoebox-partial", StringComparison.OrdinalIgnoreCase))
                .Order(StringComparer.Ordinal)
                .ToList();

        public void Dispose()
        {
            Index.Dispose();
            _source.Dispose();
            _target.Dispose();
        }
    }

    private sealed class RecordingProgress : IProgress<CopyProgress>
    {
        private readonly object _gate = new();
        private readonly List<CopyProgress> _reports = [];

        public IReadOnlyList<CopyProgress> Reports
        {
            get { lock (_gate) return _reports.ToList(); }
        }

        public void Report(CopyProgress value)
        {
            lock (_gate) _reports.Add(value);
        }
    }

    private sealed class FailingIndex(TargetIndex inner) : ICopyIndex
    {
        private int _addCalls;

        public bool FailAdd { get; init; }

        public bool FailRemove { get; init; }

        public int AddCalls => _addCalls;

        public bool TryAddFile(IndexedFile file)
        {
            Interlocked.Increment(ref _addCalls);
            return FailAdd ? throw DiskIoError() : inner.TryAddFile(file);
        }

        public IndexedFile? FindByHash(string hash) => inner.FindByHash(hash);

        public void Remove(string relativePath)
        {
            if (FailRemove) throw DiskIoError();
            inner.Remove(relativePath);
        }

        private static SqliteException DiskIoError() => new("SQLite Error 10: 'disk I/O error'.", 10);
    }

    private sealed class FlippingWriteStream(Stream inner) : Stream
    {
        private bool _flipped;

        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            var copy = buffer.AsSpan(offset, count).ToArray();
            if (!_flipped && copy.Length > 0)
            {
                _flipped = true;
                copy[0] ^= 0xFF;
            }
            inner.Write(copy);
        }

        public override void Flush() => inner.Flush();
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing) inner.Dispose();
            base.Dispose(disposing);
        }
    }

    private sealed class HookedReadStream(Stream inner, Action afterFirstRead) : Stream
    {
        private bool _fired;

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            var read = inner.Read(buffer, offset, count);
            if (!_fired)
            {
                _fired = true;
                afterFirstRead();
            }
            return read;
        }

        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing) inner.Dispose();
            base.Dispose(disposing);
        }
    }
}
