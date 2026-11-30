namespace Shoebox.Core.Model;

public sealed record SourceFile(string Path, long Size, DateTime CreationTimeLocal, DateTime LastWriteTimeUtc);
