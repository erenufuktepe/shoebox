namespace Shoebox.Core.Planning;

public enum SkipReason { AlreadyPresent, NotDownloaded, OverCap }

public sealed record CopyJob(string SourcePath, string TargetRelative, long Size, string Folder, Guid? EventId);

public sealed record CopyPlan(
    IReadOnlyList<CopyJob> Jobs,
    long Bytes,
    bool CapReached,
    IReadOnlyList<(string Path, SkipReason Reason)> Skipped,
    long RequiredFreeBytes);
