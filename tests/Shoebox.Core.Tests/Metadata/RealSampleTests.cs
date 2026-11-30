using Shoebox.Core.Metadata;

namespace Shoebox.Core.Tests.Metadata;

public class RealSampleTests
{
    private static readonly string? SampleDir = Environment.GetEnvironmentVariable("SHOEBOX_SAMPLE_DIR");

    [Fact]
    public void Heic_HasExifDateAndOffset()
    {
        Assert.SkipUnless(SampleDir is not null, "SHOEBOX_SAMPLE_DIR not set");
        var reader = new MetadataReader();

        foreach (var file in Directory.EnumerateFiles(SampleDir!, "IMG_*.HEIC"))
        {
            var meta = reader.Read(file);
            Assert.True(meta.ExifLocal is not null, $"{Path.GetFileName(file)} has no ExifLocal");
            Assert.True(meta.ExifOffset is not null, $"{Path.GetFileName(file)} has no ExifOffset");
        }
    }

    [Fact]
    public void ScreenshotPng_HasScreenshotTag()
    {
        Assert.SkipUnless(SampleDir is not null, "SHOEBOX_SAMPLE_DIR not set");
        var reader = new MetadataReader();

        foreach (var file in Directory.EnumerateFiles(SampleDir!, "IMG_*.PNG"))
        {
            var meta = reader.Read(file);
            if (meta is { Width: 1179, Height: 2556 })
                Assert.True(meta.ScreenshotTag, $"{Path.GetFileName(file)} not flagged as screenshot");
        }
    }

    [Fact]
    public void Mov_HasQuickTimeCreationWithOffset()
    {
        Assert.SkipUnless(SampleDir is not null, "SHOEBOX_SAMPLE_DIR not set");
        var reader = new MetadataReader();

        foreach (var file in Directory.EnumerateFiles(SampleDir!, "IMG_*.MOV"))
            Assert.True(reader.Read(file).QuickTimeWithOffset is not null, $"{Path.GetFileName(file)} has no QuickTimeWithOffset");
    }
}
