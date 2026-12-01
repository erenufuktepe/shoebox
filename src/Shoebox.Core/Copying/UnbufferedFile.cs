using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.Win32.SafeHandles;

namespace Shoebox.Core.Copying;

internal static unsafe class UnbufferedFile
{
    private const FileOptions NoBuffering = (FileOptions)0x20000000;
    private const int SectorAlignment = 4096;
    private const int ErrorInvalidParameter = unchecked((int)0x80070057);
    private const int ErrorNotSupported = unchecked((int)0x80070032);

    public static SafeFileHandle? TryOpen(string path)
    {
        try
        {
            return Open(path);
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException
            || e is IOException { HResult: ErrorInvalidParameter or ErrorNotSupported })
        {
            return null;
        }
    }

    public static (string Hash, long Length) Hash(string path, int bufferBytes, CancellationToken ct)
    {
        using var handle = Open(path);
        return Hash(handle, bufferBytes, ct);
    }

    // With FILE_FLAG_NO_BUFFERING every read must start at a sector-aligned offset into a sector-aligned
    // buffer and ask for whole sectors; the read that reaches the end of the file comes back short.
    public static (string Hash, long Length) Hash(SafeFileHandle handle, int bufferBytes, CancellationToken ct)
    {
        var size = Math.Max(SectorAlignment, (bufferBytes + SectorAlignment - 1) / SectorAlignment * SectorAlignment);
        var buffer = NativeMemory.AlignedAlloc((nuint)size, SectorAlignment);
        try
        {
            var span = new Span<byte>(buffer, size);
            using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var length = RandomAccess.GetLength(handle);
            long offset = 0;
            while (offset < length)
            {
                ct.ThrowIfCancellationRequested();
                var read = RandomAccess.Read(handle, span, offset);
                if (read == 0) break;
                sha.AppendData(span[..read]);
                offset += read;
            }
            return (Convert.ToHexStringLower(sha.GetHashAndReset()), offset);
        }
        finally
        {
            NativeMemory.AlignedFree(buffer);
        }
    }

    private static SafeFileHandle Open(string path) =>
        File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read, NoBuffering | FileOptions.SequentialScan);
}
