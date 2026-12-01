using System.Diagnostics;
using System.Security.Cryptography;
using Microsoft.Data.Sqlite;
using Shoebox.Core.Index;
using Shoebox.Core.Options;
using Shoebox.Core.Planning;
using Shoebox.Core.Scanning;

namespace Shoebox.Core.Copying;

public sealed record CopyProgress(int FilesDone, int FilesTotal, long BytesDone, long BytesTotal, double BytesPerSecond);

public enum CopyOutcome { Copied, Duplicate, Failed }

public sealed record CopyResult(CopyJob Job, CopyOutcome Outcome, string? Hash, string? Error);

public sealed class CopyEngine
{
    public const string PartialSuffix = ".shoebox-partial";
    private const string IndexFolder = ".shoebox";
    private const int Attempts = 2;

    private static int _bufferedFallbackLogged;

    private static readonly int[] FatalHResults =
    [
        unchecked((int)0x80070070), // ERROR_DISK_FULL
        unchecked((int)0x80070027), // ERROR_HANDLE_DISK_FULL
        unchecked((int)0x80070015), // ERROR_NOT_READY
        unchecked((int)0x80070037), // ERROR_DEV_NOT_EXIST
        unchecked((int)0x8007048F), // ERROR_DEVICE_NOT_CONNECTED
        unchecked((int)0x8007045D), // ERROR_IO_DEVICE
        unchecked((int)0x800701B1), // ERROR_NO_SUCH_DEVICE
    ];

    private readonly ICopyIndex _index;
    private readonly ShoeboxOptions _options;
    private readonly Func<string, Stream> _openSource;
    private readonly Func<string, Stream> _createTarget;
    private readonly object _commitGate = new();

    public CopyEngine(TargetIndex index, ShoeboxOptions o)
        : this(index, o, OpenSourceFile, CreatePartialFile)
    {
    }

    internal CopyEngine(
        ICopyIndex index, ShoeboxOptions o, Func<string, Stream> openSource, Func<string, Stream> createTarget)
    {
        _index = index;
        _options = o;
        _openSource = openSource;
        _createTarget = createTarget;
    }

    public async Task<IReadOnlyList<CopyResult>> RunAsync(
        CopyPlan plan, string targetRoot, IProgress<CopyProgress> progress, CancellationToken ct)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var run = new CopyRun(plan, progress);
        var parallel = new ParallelOptions { MaxDegreeOfParallelism = _options.ParallelCopies, CancellationToken = stop.Token };
        try
        {
            await Parallel.ForEachAsync(Enumerable.Range(0, plan.Jobs.Count), parallel, async (i, token) =>
            {
                var job = plan.Jobs[i];
                try
                {
                    run.Complete(i, await CopyJobAsync(job, targetRoot, token));
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                }
                catch (Exception e) when (IsFatal(e, targetRoot))
                {
                    run.Stop(e.Message);
                    await stop.CancelAsync();
                }
                catch (Exception e)
                {
                    run.Complete(i, Failed(job, e.Message));
                }
            });
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested && run.Stopped)
        {
        }

        ct.ThrowIfCancellationRequested();
        return run.Results();
    }

    public static int CleanPartials(string targetRoot)
    {
        if (!Directory.Exists(targetRoot)) return 0;
        return PartialFiles(targetRoot).Count(TryDeletePartial);
    }

    private async Task<CopyResult> CopyJobAsync(CopyJob job, string targetRoot, CancellationToken ct)
    {
        var final = Path.Combine(targetRoot, job.TargetRelative.Replace('/', Path.DirectorySeparatorChar));
        var partial = final + PartialSuffix;
        for (var attempt = 0; attempt < Attempts; attempt++)
        {
            var copy = await CopyAndVerifyAsync(job.SourcePath, targetRoot, partial, ct);
            if (copy is not null) return Commit(job, copy.Value, partial, final);
        }
        return Failed(job, "The copy did not verify after a retry: the source changed during the copy or the data did not match.");
    }

    private async Task<VerifiedCopy?> CopyAndVerifyAsync(
        string source, string targetRoot, string partial, CancellationToken ct)
    {
        var before = SourceStamp.Read(source);
        PrepareFolder(targetRoot, partial);
        var created = false;
        try
        {
            (string Hash, long Length) written;
            await using (var input = _openSource(source))
            await using (var output = _createTarget(partial))
            {
                created = true;
                written = await HashAsync(input, output, ct);
            }

            var verified = written.Hash == await ReadBackHashAsync(partial, ct)
                && written.Length == before.Size
                && SourceStamp.Read(source).SameContent(before);
            if (verified) return new VerifiedCopy(written.Hash, before);
        }
        catch when (created)
        {
            TryDeletePartial(partial);
            throw;
        }

        TryDeletePartial(partial);
        return null;
    }

    private async Task<string> ReadBackHashAsync(string partial, CancellationToken ct)
    {
        using (var handle = UnbufferedFile.TryOpen(partial))
        {
            if (handle is not null) return UnbufferedFile.Hash(handle, _options.BufferBytes, ct).Hash;
        }

        if (Interlocked.Exchange(ref _bufferedFallbackLogged, 1) == 0)
            ShoeboxLog.Write("The target drive refused unbuffered reads; copies are verified with buffered reads.");
        await using var readBack = OpenPartialForReading(partial);
        return (await HashAsync(readBack, null, ct)).Hash;
    }

    private CopyResult Commit(CopyJob job, VerifiedCopy copy, string partial, string final)
    {
        // One commit at a time: a job only sees another job's index row once that job's file is in place.
        lock (_commitGate)
        {
            try
            {
                return Place(job, copy, partial, final);
            }
            finally
            {
                TryDeletePartial(partial);
            }
        }
    }

    private CopyResult Place(CopyJob job, VerifiedCopy copy, string partial, string final)
    {
        var entry = new IndexedFile(
            copy.Hash, copy.Source.Size, job.TargetRelative, job.SourcePath,
            copy.Source.Size, copy.Source.WriteUtc, job.EventId);
        if (!_index.TryAddFile(entry))
        {
            return _index.FindByHash(copy.Hash) is not null
                ? new CopyResult(job, CopyOutcome.Duplicate, copy.Hash, null)
                : Failed(job, $"The index already has a different file at {job.TargetRelative}.");
        }

        try
        {
            File.SetCreationTimeUtc(partial, copy.Source.CreationUtc);
            File.SetLastWriteTimeUtc(partial, copy.Source.WriteUtc);
            File.Move(partial, final, overwrite: false);
        }
        catch (Exception moveError)
        {
            ForgetRow(job.TargetRelative, moveError);
            throw;
        }
        return new CopyResult(job, CopyOutcome.Copied, copy.Hash, null);
    }

    private void ForgetRow(string relativePath, Exception moveError)
    {
        try
        {
            _index.Remove(relativePath);
        }
        catch (SqliteException e)
        {
            throw new IndexUndoFailedException(
                $"{moveError.Message} Shoebox could not undo the index row for {relativePath}: {e.Message}", e);
        }
    }

    private async Task<(string Hash, long Length)> HashAsync(Stream input, Stream? output, CancellationToken ct)
    {
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[_options.BufferBytes];
        long length = 0;
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            var read = await input.ReadAsync(buffer, ct);
            if (read == 0) break;
            sha.AppendData(buffer, 0, read);
            if (output is not null) await output.WriteAsync(buffer.AsMemory(0, read), ct);
            length += read;
        }

        if (output is FileStream file) file.Flush(flushToDisk: true);
        else output?.Flush();
        return (Convert.ToHexStringLower(sha.GetHashAndReset()), length);
    }

    private static void PrepareFolder(string targetRoot, string partial)
    {
        if (!Directory.Exists(targetRoot))
            throw new DirectoryNotFoundException($"The target folder is not available: {targetRoot}");
        Directory.CreateDirectory(Path.GetDirectoryName(partial)!);
    }

    private static bool IsFatal(Exception e, string targetRoot) => e switch
    {
        DirectoryNotFoundException => !Directory.Exists(targetRoot),
        IOException io => FatalHResults.Contains(io.HResult),
        SqliteException or IndexUndoFailedException => true,
        _ => false,
    };

    private static CopyResult Failed(CopyJob job, string error) => new(job, CopyOutcome.Failed, null, error);

    private static bool TryDeletePartial(string path)
    {
        if (!path.EndsWith(PartialSuffix, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"Refusing to delete a file that is not a Shoebox partial: {path}");
        try
        {
            File.Delete(path);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static List<string> PartialFiles(string targetRoot)
    {
        var indexFolder = Path.GetFullPath(Path.Combine(targetRoot, IndexFolder));
        var options = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
        var found = new List<string>();
        var pending = new Stack<DirectoryInfo>([new DirectoryInfo(targetRoot)]);
        while (pending.TryPop(out var dir))
        {
            found.AddRange(dir.EnumerateFiles("*" + PartialSuffix, options)
                .Where(f => f.Name.EndsWith(PartialSuffix, StringComparison.OrdinalIgnoreCase))
                .Select(f => f.FullName));
            foreach (var sub in dir.EnumerateDirectories("*", options))
            {
                if (!string.Equals(sub.FullName, indexFolder, StringComparison.OrdinalIgnoreCase))
                    pending.Push(sub);
            }
        }
        return found;
    }

    private static FileStream OpenSourceFile(string path) => new(
        path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete,
        bufferSize: 0, FileOptions.Asynchronous | FileOptions.SequentialScan);

    private static FileStream CreatePartialFile(string path) => new(
        path, FileMode.CreateNew, FileAccess.Write, FileShare.None,
        bufferSize: 0, FileOptions.Asynchronous);

    private static FileStream OpenPartialForReading(string path) => new(
        path, FileMode.Open, FileAccess.Read, FileShare.Read,
        bufferSize: 0, FileOptions.Asynchronous | FileOptions.SequentialScan);

    private sealed class IndexUndoFailedException(string message, Exception inner) : Exception(message, inner);

    private readonly record struct SourceStamp(long Size, DateTime WriteUtc, DateTime CreationUtc)
    {
        public static SourceStamp Read(string path)
        {
            var info = new FileInfo(path);
            if (!info.Exists) throw new FileNotFoundException($"Source file is missing: {path}", path);
            if (SourceScanner.IsPlaceholder(info.Attributes)) throw new IOException("File is no longer downloaded on this PC");
            return new SourceStamp(info.Length, info.LastWriteTimeUtc, info.CreationTimeUtc);
        }

        public bool SameContent(SourceStamp other) => Size == other.Size && WriteUtc == other.WriteUtc;
    }

    private readonly record struct VerifiedCopy(string Hash, SourceStamp Source);

    private sealed class CopyRun(CopyPlan plan, IProgress<CopyProgress> progress)
    {
        private readonly CopyResult?[] _results = new CopyResult?[plan.Jobs.Count];
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private readonly object _gate = new();
        private int _filesDone;
        private long _bytesDone;
        private string? _fatalError;

        public bool Stopped
        {
            get { lock (_gate) return _fatalError is not null; }
        }

        public void Complete(int index, CopyResult result)
        {
            lock (_gate)
            {
                _results[index] = result;
                _filesDone++;
                _bytesDone += result.Job.Size;
                var seconds = _clock.Elapsed.TotalSeconds;
                progress.Report(new CopyProgress(
                    _filesDone, _results.Length, _bytesDone, plan.Bytes, seconds > 0 ? _bytesDone / seconds : 0));
            }
        }

        public void Stop(string error)
        {
            lock (_gate) _fatalError ??= error;
        }

        public IReadOnlyList<CopyResult> Results()
        {
            lock (_gate)
            {
                return _results
                    .Select((r, i) => r ?? Failed(plan.Jobs[i], _fatalError ?? "The run stopped before this file was copied."))
                    .ToList();
            }
        }
    }
}
