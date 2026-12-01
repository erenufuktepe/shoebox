namespace Shoebox.Core.Index;

public sealed record VerifyResult(int Checked, long Bytes, IReadOnlyList<IndexedFile> Bad);
