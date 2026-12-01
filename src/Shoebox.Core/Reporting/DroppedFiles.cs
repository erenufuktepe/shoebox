using Shoebox.Core.Copying;
using Shoebox.Core.Index;
using Shoebox.Core.Planning;

namespace Shoebox.Core.Reporting;

internal sealed record DroppedFiles(int CopiedAgain, IReadOnlyList<string> MissingEverywhere, IReadOnlyList<string> Settled)
{
    public static DroppedFiles Sort(
        IReadOnlyList<IndexedFile> dropped,
        IEnumerable<string> sourcePaths,
        CopyPlan plan,
        IReadOnlyList<CopyResult> results)
    {
        var inSource = sourcePaths.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var copied = results.Where(r => r.Outcome == CopyOutcome.Copied)
            .Select(r => r.Job.SourcePath)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var onDrive = results.Where(r => r.Outcome == CopyOutcome.Duplicate)
            .Select(r => r.Job.SourcePath)
            .Concat(plan.Skipped.Where(x => x.Reason == SkipReason.AlreadyPresent).Select(x => x.Path))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var missing = dropped.Where(d => !inSource.Contains(d.SourcePath)).ToList();
        var copiedAgain = dropped.Where(d => copied.Contains(d.SourcePath)).ToList();
        var settled = missing.Concat(copiedAgain)
            .Concat(dropped.Where(d => onDrive.Contains(d.SourcePath)))
            .Select(d => d.RelativePath)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        return new DroppedFiles(
            copiedAgain.Select(d => d.SourcePath).Distinct(StringComparer.OrdinalIgnoreCase).Count(),
            missing.Select(d => d.RelativePath).ToList(),
            settled);
    }
}
