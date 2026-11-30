using Shoebox.Core.Metadata;
using Shoebox.Core.Model;

namespace Shoebox.Core.Tests.Metadata;

public class ScreenshotDetectorTests
{
    private static readonly ScreenshotDetector Detector = new();

    private static MediaMetadata Sized(int width, int height, string? make = null, string? model = null) =>
        MediaMetadata.Empty with { Width = width, Height = height, Make = make, Model = model };

    [Fact]
    public void Tagged_IsScreenshot()
    {
        var m = MediaMetadata.Empty with { ScreenshotTag = true };

        Assert.True(Detector.IsScreenshot(".jpg", m));
    }

    [Fact]
    public void UntaggedPng_ScreenSize_NoCamera_IsScreenshot()
    {
        Assert.True(Detector.IsScreenshot(".png", Sized(1179, 2556)));
    }

    [Fact]
    public void UntaggedPng_Landscape_IsScreenshot()
    {
        Assert.True(Detector.IsScreenshot(".png", Sized(2556, 1179)));
    }

    [Fact]
    public void UppercaseExtension_IsScreenshot()
    {
        Assert.True(Detector.IsScreenshot(".PNG", Sized(1179, 2556)));
    }

    [Fact]
    public void Jpeg_ScreenSize_IsNot()
    {
        Assert.False(Detector.IsScreenshot(".jpg", Sized(750, 1334)));
    }

    [Fact]
    public void CameraPhoto_IsNot()
    {
        Assert.False(Detector.IsScreenshot(".heic", Sized(3024, 4032, make: "Apple")));
    }

    [Fact]
    public void Png_WithCamera_ScreenSize_IsNot()
    {
        Assert.False(Detector.IsScreenshot(".png", Sized(1179, 2556, model: "iPhone 16")));
    }

    [Fact]
    public void Png_OddSize_IsNot()
    {
        Assert.False(Detector.IsScreenshot(".png", Sized(1000, 1000)));
    }

    [Fact]
    public void Png_NoDimensions_IsNot()
    {
        Assert.False(Detector.IsScreenshot(".png", MediaMetadata.Empty));
    }
}
