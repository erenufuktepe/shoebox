using Shoebox.Core.Grouping;

namespace Shoebox.Core.Tests.Grouping;

public class FolderNamerTests
{
    [Fact]
    public void EventFolder_Format()
    {
        Assert.Equal("2026/2026-06 Istanbul, Türkiye", FolderNamer.EventFolder(new DateTime(2026, 6, 28), "Istanbul, Türkiye"));
    }

    [Fact]
    public void EventFolder_NullPlace_IsUnknown()
    {
        Assert.Equal("2026/2026-06 Unknown", FolderNamer.EventFolder(new DateTime(2026, 6, 28), null));
    }

    [Fact]
    public void EventFolder_PlaceThatSanitizesToEmpty_IsUnknown()
    {
        Assert.Equal("2026/2026-06 Unknown", FolderNamer.EventFolder(new DateTime(2026, 6, 28), "/:*?"));
    }

    [Fact]
    public void Sanitize_StripsInvalid_TrimsDots()
    {
        Assert.Equal("ABC", FolderNamer.Sanitize("A/B:C*?\"<>|.. "));
    }

    [Fact]
    public void Sanitize_RemovesControlCharacters()
    {
        Assert.Equal("ABC", FolderNamer.Sanitize("A\tB\nC"));
    }

    [Fact]
    public void Sanitize_KeepsCommasAndNonAsciiLetters()
    {
        Assert.Equal("Istanbul, Türkiye", FolderNamer.Sanitize("Istanbul, Türkiye"));
    }

    [Fact]
    public void Sanitize_EmptyResult_IsUnknown()
    {
        Assert.Equal("Unknown", FolderNamer.Sanitize("..  "));
    }

    [Fact]
    public void ScreenshotFolder_Format()
    {
        Assert.Equal("Screenshots/2025", FolderNamer.ScreenshotFolder(2025));
    }
}
