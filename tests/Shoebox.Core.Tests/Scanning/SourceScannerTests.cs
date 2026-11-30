using Shoebox.Core.Scanning;
using Shoebox.Core.Tests.TestSupport;

namespace Shoebox.Core.Tests.Scanning;

public class SourceScannerTests
{
    [Fact]
    public void IsPlaceholder_RecallOnDataAccess_True() =>
        Assert.True(SourceScanner.IsPlaceholder((FileAttributes)0x401620));

    [Fact]
    public void IsPlaceholder_Offline_True() =>
        Assert.True(SourceScanner.IsPlaceholder(FileAttributes.Offline));

    [Fact]
    public void IsPlaceholder_Archive_False() =>
        Assert.False(SourceScanner.IsPlaceholder(FileAttributes.Archive));

    [Theory]
    [InlineData(".HEIC", true)]
    [InlineData(".jpg", true)]
    [InlineData(".WEBP", true)]
    [InlineData(".MOV", true)]
    [InlineData(".txt", false)]
    [InlineData(".aae", false)]
    public void IsMediaExtension_IsCaseInsensitive(string ext, bool expected) =>
        Assert.Equal(expected, SourceScanner.IsMediaExtension(ext));

    [Fact]
    public void Scan_FindsMediaRecursively_IgnoresOthers()
    {
        using var dir = new TempDir();
        Directory.CreateDirectory(Path.Combine(dir.Path, "sub"));
        var a = Path.Combine(dir.Path, "a.HEIC");
        var b = Path.Combine(dir.Path, "sub", "b.mov");
        var c = Path.Combine(dir.Path, "c.txt");
        File.WriteAllText(a, "x");
        File.WriteAllText(b, "yy");
        File.WriteAllText(c, "z");

        var result = new SourceScanner().Scan(dir.Path, CancellationToken.None);

        Assert.Equal(new[] { a, b }.OrderBy(p => p), result.Files.Select(f => f.Path).OrderBy(p => p));
        Assert.Equal(new[] { c }, result.Ignored);
        Assert.Empty(result.NotDownloaded);
        Assert.Equal(2, result.Files.Single(f => f.Path == b).Size);
    }

    [Fact]
    public void Scan_DoesNotModifySource()
    {
        using var dir = new TempDir();
        File.WriteAllText(Path.Combine(dir.Path, "a.jpg"), "x");
        File.WriteAllText(Path.Combine(dir.Path, "b.txt"), "yy");

        List<(string, long, DateTime)> Snapshot() => new DirectoryInfo(dir.Path)
            .EnumerateFiles("*", SearchOption.AllDirectories)
            .Select(f => (f.FullName, f.Length, f.LastWriteTimeUtc))
            .OrderBy(t => t.FullName)
            .ToList();

        var before = Snapshot();
        new SourceScanner().Scan(dir.Path, CancellationToken.None);

        Assert.Equal(before, Snapshot());
    }
}
