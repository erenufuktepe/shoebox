using Shoebox.Core.Reporting;

namespace Shoebox.Core.Tests.Reporting;

public class IgnoredFilesTests
{
    [Fact]
    public void ByExtension_CountsCaseInsensitive_MostFirst()
    {
        var text = IgnoredFiles.ByExtension(
            [@"C:\S\a.AAE", @"C:\S\b.aae", @"C:\S\c.avi", @"C:\S\README", @"C:\S\d.aae", @"C:\S\e.AVI", @"C:\S\f.txt"]);

        Assert.Equal(".aae 3, .avi 2, (no extension) 1, .txt 1", text);
    }

    [Fact]
    public void ByExtension_None_IsEmpty()
    {
        Assert.Equal("", IgnoredFiles.ByExtension([]));
    }
}
