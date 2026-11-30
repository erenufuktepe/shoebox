namespace Shoebox.Core.Index;

public sealed record IndexedFile(
    string Hash,
    long Size,
    string RelativePath,
    string SourcePath,
    long SourceSize,
    DateTime SourceWriteUtc,
    Guid? EventId);
