using System.Globalization;
using Microsoft.Data.Sqlite;
using Shoebox.Core.Copying;
using Shoebox.Core.Grouping;
using Shoebox.Core.Index;
using Shoebox.Core.Metadata;
using Shoebox.Core.Options;
using Shoebox.Core.Places;
using Shoebox.Core.Planning;
using Shoebox.Core.Reporting;
using Shoebox.Core.Session;

namespace Shoebox.Core;

public sealed class ShoeboxService
{
    private const double BytesPerGb = 1024d * 1024 * 1024;

    private readonly IPlaceLookup _places;
    private readonly IFileHasher _hasher;
    private readonly TimeProvider _clock;
    private readonly IMetadataReader _reader;
    private readonly TimeZoneInfo _zone;

    public ShoeboxService(IPlaceLookup places, IFileHasher hasher, TimeProvider clock)
        : this(places, hasher, clock, new MetadataReader(), TimeZoneInfo.Local)
    {
    }

    internal ShoeboxService(
        IPlaceLookup places, IFileHasher hasher, TimeProvider clock, IMetadataReader reader, TimeZoneInfo zone)
    {
        _places = places;
        _hasher = hasher;
        _clock = clock;
        _reader = reader;
        _zone = zone;
    }

    public Task<PreviewSession> ScanAsync(
        string source, string target, ShoeboxOptions o, IProgress<string> status, CancellationToken ct)
    {
        var pipeline = new ScanPipeline(_places, _reader, new DateResolver(_clock, _zone));
        return Task.Run(() => pipeline.RunAsync(source, target, o, status, ct), ct);
    }

    public Task<(CopyPlan Plan, string? Warning)> PlanAsync(PreviewSession s, CancellationToken ct) =>
        Task.Run(() =>
        {
            FolderRules.RequireFolder(s.Target, "target");
            using var index = TargetIndex.Open(s.Target);
            var plan = new CopyPlanner(index, _hasher, s.Options).Plan(s.Result, s.NotDownloaded, s.Target, ct);
            return (plan, SpaceWarning(s.Target, plan.RequiredFreeBytes));
        }, ct);

    public Task<RunSummary> CopyAsync(
        CopyPlan plan, PreviewSession s, IProgress<CopyProgress> p, CancellationToken ct) =>
        Task.Run(async () =>
        {
            FolderRules.RequireFolder(s.Target, "target");
            var started = _clock.GetTimestamp();
            using var index = TargetIndex.Open(s.Target);
            SaveFolders(index, plan, s.Result);
            var results = await new CopyEngine(index, s.Options).RunAsync(plan, s.Target, p, ct);
            var dropped = DroppedFiles.Sort(s.Dropped, SourcePaths(s), plan, results);
            var summary = Summarize(s, plan, results, dropped, _clock.GetElapsedTime(started));
            var saved = RunReport.TrySave(s.Target, summary, TimeZoneInfo.ConvertTime(_clock.GetUtcNow(), _zone).DateTime);
            if (saved.ReportPath is not null) ForgetSettled(index, dropped);
            return saved;
        }, ct);

    public Task<VerifyResult> VerifyDriveAsync(
        string target, IProgress<CopyProgress> p, CancellationToken ct) =>
        Task.Run(() =>
        {
            FolderRules.RequireFolder(target, "target");
            using var index = TargetIndex.OpenExisting(target);
            return Verify(index, target, p, ct);
        }, ct);

    private static void SaveFolders(TargetIndex index, CopyPlan plan, GroupingResult grouping)
    {
        var homes = Homes(grouping);
        var overCap = plan.Skipped.Where(x => x.Reason == SkipReason.OverCap).Select(x => homes[x.Path]).ToList();
        var eventIds = plan.Jobs.Select(j => j.EventId)
            .Concat(overCap.Select(h => h.EventId))
            .OfType<Guid>()
            .ToHashSet();

        index.UpsertEvents(grouping.Events.Where(e => eventIds.Contains(e.Id)));
        index.SaveAssignments(plan.Jobs.Select(j => (j.SourcePath, j.Folder))
            .Concat(overCap.Select(h => (h.SourcePath, h.Folder))));
    }

    private static Dictionary<string, (string SourcePath, string Folder, Guid? EventId)> Homes(GroupingResult grouping)
    {
        var events = grouping.Events.SelectMany(e => e.Items.Select(i => (i.File.Path, e.Folder, (Guid?)e.Id)));
        var screenshots = grouping.ScreenshotsByYear.SelectMany(y =>
            y.Value.Select(i => (i.File.Path, FolderNamer.ScreenshotFolder(y.Key), (Guid?)null)));
        return events.Concat(screenshots).ToDictionary(h => h.Path);
    }

    private static void ForgetSettled(TargetIndex index, DroppedFiles dropped)
    {
        try
        {
            index.ClearDropped(dropped.Settled);
        }
        catch (SqliteException e)
        {
            ShoeboxLog.Write($"Could not clear reported lost files from the index; they will be reported again: {e.Message}");
        }
    }

    private static IEnumerable<string> SourcePaths(PreviewSession s) =>
        s.Result.Events.SelectMany(e => e.Items)
            .Concat(s.Result.ScreenshotsByYear.Values.SelectMany(l => l))
            .Select(i => i.File.Path)
            .Concat(s.NotDownloaded);

    private static RunSummary Summarize(
        PreviewSession s, CopyPlan plan, IReadOnlyList<CopyResult> results, DroppedFiles dropped, TimeSpan duration)
    {
        var copied = results.Where(r => r.Outcome == CopyOutcome.Copied).ToList();
        var failures = results.Where(r => r.Outcome == CopyOutcome.Failed)
            .Select(r => (r.Job.SourcePath, r.Error ?? "Unknown error."))
            .ToList();
        int Skipped(SkipReason reason) => plan.Skipped.Count(x => x.Reason == reason);

        return new RunSummary(
            Scanned: s.Scanned,
            Ignored: s.Ignored.Count,
            IgnoredByExtension: IgnoredFiles.ByExtension(s.Ignored),
            MetadataUnreadable: s.MetadataUnreadable,
            Copied: copied.Count,
            AlreadyPresent: Skipped(SkipReason.AlreadyPresent) + results.Count(r => r.Outcome == CopyOutcome.Duplicate),
            NotDownloaded: Skipped(SkipReason.NotDownloaded),
            OverCap: Skipped(SkipReason.OverCap),
            Failed: failures.Count,
            CopiedAgain: dropped.CopiedAgain,
            Bytes: copied.Sum(r => r.Job.Size),
            Duration: duration,
            CapReached: plan.CapReached,
            Failures: failures,
            MissingEverywhere: dropped.MissingEverywhere);
    }

    private VerifyResult Verify(
        TargetIndex index, string target, IProgress<CopyProgress> p, CancellationToken ct)
    {
        var files = index.Files();
        var totalBytes = files.Sum(f => f.Size);
        var started = _clock.GetTimestamp();
        var bad = new List<IndexedFile>();
        long bytesDone = 0;
        for (var i = 0; i < files.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var file = files[i];
            if (!Matches(Path.Combine(target, file.RelativePath.Replace('/', Path.DirectorySeparatorChar)), file.Hash, ct))
            {
                index.Drop(file);
                bad.Add(file);
            }

            bytesDone += file.Size;
            var seconds = _clock.GetElapsedTime(started).TotalSeconds;
            p.Report(new CopyProgress(i + 1, files.Count, bytesDone, totalBytes, seconds > 0 ? bytesDone / seconds : 0));
        }
        return new VerifyResult(files.Count, totalBytes, bad);
    }

    private bool Matches(string path, string hash, CancellationToken ct)
    {
        try
        {
            return File.Exists(path) && _hasher.Hash(path, ct) == hash;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static string? SpaceWarning(string target, long requiredBytes)
    {
        long free;
        try
        {
            free = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(target))!).AvailableFreeSpace;
        }
        catch (Exception e) when (e is ArgumentException or IOException or UnauthorizedAccessException)
        {
            return null;
        }

        return requiredBytes > free
            ? $"This run needs {Gb(requiredBytes)} but the target drive has only {Gb(free)} free."
            : null;
    }

    private static string Gb(long bytes) =>
        (bytes / BytesPerGb).ToString("0.0", CultureInfo.InvariantCulture) + " GB";
}
