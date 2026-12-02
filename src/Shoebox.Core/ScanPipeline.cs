using System.Globalization;
using Shoebox.Core.Copying;
using Shoebox.Core.Grouping;
using Shoebox.Core.Index;
using Shoebox.Core.Metadata;
using Shoebox.Core.Model;
using Shoebox.Core.Options;
using Shoebox.Core.Places;
using Shoebox.Core.Scanning;
using Shoebox.Core.Session;

namespace Shoebox.Core;

internal sealed class ScanPipeline(IPlaceLookup places, IMetadataReader reader, DateResolver dates)
{
    private const int StatusEvery = 100;

    private static readonly HashSet<string> VideoExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mov", ".mp4", ".m4v",
    };

    private readonly SourceScanner _scanner = new();
    private readonly ScreenshotDetector _screenshots = new();

    public async Task<PreviewSession> RunAsync(
        string source, string target, ShoeboxOptions options, IProgress<string> status, CancellationToken ct)
    {
        FolderRules.ValidatePair(source, target);
        status.Report("Cleaning up unfinished copies…");
        CopyEngine.CleanPartials(target);
        using var index = TargetIndex.Open(target);
        status.Report("Checking the drive…");
        index.Reconcile(target);
        var dropped = index.Dropped();

        status.Report("Scanning…");
        var scan = _scanner.Scan(source, ct);
        var metadata = await ReadMetadataAsync(scan.Files, status, ct);
        var items = BuildItems(scan.Files, metadata);

        ct.ThrowIfCancellationRequested();
        status.Report("Grouping…");
        var grouping = new EventGrouper(options).Group(items, index.Events(), index.AssignedFolders());
        var onDrive = items
            .Where(i => index.TryGetBySource(i.File.Path, i.File.Size, i.File.LastWriteTimeUtc, out _))
            .Select(i => i.File.Path)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var unreadable = scan.Files.Where((f, i) => metadata[i].ReadFailed && f.Size > 0).Count();
        return new PreviewSession(
            source, target, options, grouping, scan.NotDownloaded, dropped, onDrive, index.Locks(), scan.Ignored, unreadable);
    }

    private async Task<MediaMetadata[]> ReadMetadataAsync(
        IReadOnlyList<SourceFile> files, IProgress<string> status, CancellationToken ct)
    {
        var metadata = new MediaMetadata[files.Count];
        var done = 0;
        var parallel = new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount, CancellationToken = ct };
        await Parallel.ForEachAsync(Enumerable.Range(0, files.Count), parallel, (i, _) =>
        {
            metadata[i] = ReadLocal(files[i].Path);
            var n = Interlocked.Increment(ref done);
            if (n % StatusEvery == 0 || n == files.Count)
                status.Report(string.Create(CultureInfo.InvariantCulture, $"Reading metadata {n:N0} / {files.Count:N0}"));
            return ValueTask.CompletedTask;
        });
        return metadata;
    }

    private MediaMetadata ReadLocal(string path)
    {
        try
        {
            // The file may have gone back to the cloud since the scan; opening it would download it.
            return SourceScanner.IsPlaceholder(File.GetAttributes(path)) ? MediaMetadata.Empty : reader.Read(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return MediaMetadata.Unreadable;
        }
    }

    private List<MediaItem> BuildItems(IReadOnlyList<SourceFile> files, MediaMetadata[] metadata)
    {
        var resolved = files.Select((f, i) => (dates.Resolve(f, metadata[i]), metadata[i].Location)).ToList();
        var fixedDates = dates.FixUtcOnly(resolved);
        return files.Select((f, i) => ToItem(f, metadata[i], fixedDates[i])).ToList();
    }

    private MediaItem ToItem(SourceFile file, MediaMetadata meta, ResolvedDate date)
    {
        var extension = Path.GetExtension(file.Path);
        return new MediaItem(
            file,
            meta,
            date.Local,
            date.Offset,
            date.Guessed,
            VideoExtensions.Contains(extension),
            _screenshots.IsScreenshot(extension, meta),
            meta.Location is { } point ? places.Find(point) : null,
            PairKeys.For(file.Path));
    }
}
