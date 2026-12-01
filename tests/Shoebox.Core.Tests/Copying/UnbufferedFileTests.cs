using System.Security.Cryptography;
using Shoebox.Core.Copying;
using Shoebox.Core.Tests.TestSupport;

namespace Shoebox.Core.Tests.Copying;

public class UnbufferedFileTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(511)]
    [InlineData(4095)]
    [InlineData(4096)]
    [InlineData(4097)]
    [InlineData(8192 + 100)]
    [InlineData(3 * 8192)]
    [InlineData(1_000_003)]
    public void Hash_MatchesSha256_ForAnyLength(int length)
    {
        using var dir = new TempDir();
        var path = Path.Combine(dir.Path, "file.bin");
        var bytes = new byte[length];
        new Random(length).NextBytes(bytes);
        File.WriteAllBytes(path, bytes);

        var (hash, read) = UnbufferedFile.Hash(path, bufferBytes: 8192, CancellationToken.None);

        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(bytes)), hash);
        Assert.Equal(length, read);
    }

    [Fact]
    public void Hash_BufferSizeNotASectorMultiple_StillMatches()
    {
        using var dir = new TempDir();
        var path = Path.Combine(dir.Path, "file.bin");
        var bytes = new byte[20_000];
        new Random(7).NextBytes(bytes);
        File.WriteAllBytes(path, bytes);

        var (hash, _) = UnbufferedFile.Hash(path, bufferBytes: 5000, CancellationToken.None);

        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(bytes)), hash);
    }
}
