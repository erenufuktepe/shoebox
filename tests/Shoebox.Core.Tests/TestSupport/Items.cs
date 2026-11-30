using Shoebox.Core.Grouping;
using Shoebox.Core.Model;

namespace Shoebox.Core.Tests.TestSupport;

public static class Items
{
    public const string DefaultDirectory = @"C:\Source";

    public static MediaItem Photo(
        string name,
        DateTime local,
        GeoPoint? at = null,
        Place? place = null,
        string directory = DefaultDirectory,
        TimeSpan? offset = null,
        bool dateGuessed = false,
        long size = 1024) =>
        Create(name, local, at, place, directory, offset, dateGuessed, size, isVideo: false, isScreenshot: false);

    public static MediaItem Video(
        string name,
        DateTime local,
        GeoPoint? at = null,
        Place? place = null,
        string directory = DefaultDirectory,
        TimeSpan? offset = null,
        bool dateGuessed = false,
        long size = 4096) =>
        Create(name, local, at, place, directory, offset, dateGuessed, size, isVideo: true, isScreenshot: false);

    public static MediaItem Screenshot(
        string name,
        DateTime local,
        string directory = DefaultDirectory,
        TimeSpan? offset = null,
        bool dateGuessed = false,
        long size = 512) =>
        Create(name, local, null, null, directory, offset, dateGuessed, size, isVideo: false, isScreenshot: true);

    public static MediaItem Create(
        string name,
        DateTime local,
        GeoPoint? at,
        Place? place,
        string directory,
        TimeSpan? offset,
        bool dateGuessed,
        long size,
        bool isVideo,
        bool isScreenshot)
    {
        var path = Path.Combine(directory, name);
        var file = new SourceFile(path, size, local, DateTime.SpecifyKind(local, DateTimeKind.Utc));
        var meta = MediaMetadata.Empty with { Location = at, ScreenshotTag = isScreenshot };
        return new MediaItem(file, meta, local, offset, dateGuessed, isVideo, isScreenshot, place, PairKeys.For(path));
    }
}
