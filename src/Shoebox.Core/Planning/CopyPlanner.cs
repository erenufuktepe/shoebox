using Shoebox.Core.Copying;
using Shoebox.Core.Grouping;
using Shoebox.Core.Index;
using Shoebox.Core.Model;
using Shoebox.Core.Options;

namespace Shoebox.Core.Planning;

public sealed class CopyPlanner(TargetIndex index, IFileHasher hasher, ShoeboxOptions options)
{
    private sealed record PlanUnit(DateTime Key, string Folder, Guid? EventId, IReadOnlyList<MediaItem> Items);

    public CopyPlan Plan(
        GroupingResult grouping,
        IReadOnlyList<string> notDownloaded,
        string targetRoot,
        CancellationToken ct)
    {
        var skipped = notDownloaded.Select(p => (p, SkipReason.NotDownloaded)).ToList();
        var jobs = new List<CopyJob>();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long bytes = 0;
        var capReached = false;

        foreach (var unit in Units(grouping))
        {
            ct.ThrowIfCancellationRequested();
            var pending = new List<MediaItem>();
            foreach (var item in unit.Items)
            {
                if (IsPresent(item.File, ct)) skipped.Add((item.File.Path, SkipReason.AlreadyPresent));
                else pending.Add(item);
            }

            var unitBytes = pending.Sum(i => i.File.Size);
            capReached |= bytes + unitBytes > options.CapBytes;
            if (capReached)
            {
                skipped.AddRange(pending.Select(i => (i.File.Path, SkipReason.OverCap)));
                continue;
            }

            foreach (var item in pending)
                jobs.Add(new CopyJob(
                    item.File.Path, UniqueTarget(unit.Folder, item.File.Path, targetRoot, used),
                    item.File.Size, unit.Folder, unit.EventId));
            bytes += unitBytes;
        }

        return new CopyPlan(jobs, bytes, capReached, skipped, bytes);
    }

    private bool IsPresent(SourceFile file, CancellationToken ct)
    {
        if (index.TryGetBySource(file.Path, file.Size, file.LastWriteTimeUtc, out _)) return true;
        return index.HasSize(file.Size) && index.FindByHash(hasher.Hash(file.Path, ct)) is not null;
    }

    private static string UniqueTarget(string folder, string sourcePath, string targetRoot, HashSet<string> used)
    {
        var name = Path.GetFileName(sourcePath);
        var stem = Path.GetFileNameWithoutExtension(name);
        var extension = Path.GetExtension(name);
        var candidate = $"{folder}/{name}";
        for (var n = 2; Taken(candidate, targetRoot, used); n++)
            candidate = $"{folder}/{stem} ({n}){extension}";
        used.Add(candidate);
        return candidate;
    }

    private static bool Taken(string relative, string targetRoot, HashSet<string> used) =>
        used.Contains(relative)
        || File.Exists(Path.Combine(targetRoot, relative.Replace('/', Path.DirectorySeparatorChar)));

    private static IEnumerable<PlanUnit> Units(GroupingResult grouping)
    {
        var units = grouping.Events.SelectMany(e => Split(e.Items).Select(g => new PlanUnit(e.Start, e.Folder, e.Id, g)));
        var screenshots = grouping.ScreenshotsByYear.SelectMany(y =>
            Split(y.Value).Select(g => new PlanUnit(
                (g.FirstOrDefault(i => !i.IsVideo) ?? g[0]).TakenLocal,
                FolderNamer.ScreenshotFolder(y.Key), null, g)));
        return units.Concat(screenshots)
            .OrderBy(u => u.Key)
            .ThenBy(u => u.Items[0].File.Path, StringComparer.Ordinal);
    }

    private static IEnumerable<List<MediaItem>> Split(IEnumerable<MediaItem> items) =>
        items.GroupBy(i => i.PairKey, StringComparer.Ordinal)
            .Select(g => g.Order(ItemOrder.Instance).ToList());
}
