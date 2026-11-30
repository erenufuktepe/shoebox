using System.Security.Cryptography;

namespace Shoebox.Core.Copying;

public interface IFileHasher
{
    string Hash(string path, CancellationToken ct);
}

public sealed class Sha256FileHasher(int bufferBytes = 1024 * 1024) : IFileHasher
{
    public string Hash(string path, CancellationToken ct)
    {
        using var stream = new FileStream(
            path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, bufferBytes);
        using var sha = SHA256.Create();
        var buffer = new byte[bufferBytes];
        int read;
        while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
        {
            ct.ThrowIfCancellationRequested();
            sha.TransformBlock(buffer, 0, read, null, 0);
        }
        ct.ThrowIfCancellationRequested();
        sha.TransformFinalBlock([], 0, 0);
        return Convert.ToHexStringLower(sha.Hash!);
    }
}
