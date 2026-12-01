using MetadataExtractor;
using MetadataExtractor.Formats.Exif;
using MetadataExtractor.Formats.QuickTime;
using Shoebox.Core.Metadata;
using Shoebox.Core.Model;
using Shoebox.Core.Tests.TestSupport;

namespace Shoebox.Core.Tests.Metadata;

public class MetadataReaderTests
{
    [Fact]
    public void Exif_DateAndOffset()
    {
        var sub = new ExifSubIfdDirectory();
        sub.Set(ExifDirectoryBase.TagDateTimeOriginal, "2026:11:25 20:09:58");
        sub.Set(ExifDirectoryBase.TagTimeZoneOriginal, "-06:00");

        var result = MetadataReader.FromDirectories([sub]);

        Assert.Equal(new DateTime(2026, 11, 25, 20, 9, 58), result.ExifLocal);
        Assert.Equal(TimeSpan.FromHours(-6), result.ExifOffset);
    }

    [Fact]
    public void Gps_FromGpsDirectory()
    {
        var gps = new GpsDirectory();
        gps.Set(GpsDirectory.TagLatitudeRef, "N");
        gps.Set(GpsDirectory.TagLatitude, new[] { new Rational(38, 1), new Rational(57, 1), new Rational(6, 1) });
        gps.Set(GpsDirectory.TagLongitudeRef, "W");
        gps.Set(GpsDirectory.TagLongitude, new[] { new Rational(92, 1), new Rational(20, 1), new Rational(3, 1) });

        var result = MetadataReader.FromDirectories([gps]);

        Assert.NotNull(result.Location);
        Assert.Equal(38.9517, result.Location!.Value.Lat, 3);
        Assert.Equal(-92.3342, result.Location.Value.Lon, 3);
    }

    [Fact]
    public void QuickTime_Iso6709_AndCreationDate()
    {
        var qt = new QuickTimeMetadataHeaderDirectory();
        qt.Set(QuickTimeMetadataHeaderDirectory.TagGpsLocation, "+38.9517-092.3341+215.000/");
        qt.Set(QuickTimeMetadataHeaderDirectory.TagCreationDate, "2024-03-08T17:27:53-0600");

        var result = MetadataReader.FromDirectories([qt]);

        Assert.Equal(38.9517, result.Location!.Value.Lat, 4);
        Assert.Equal(-92.3341, result.Location.Value.Lon, 4);
        Assert.Equal(new DateTimeOffset(2024, 3, 8, 17, 27, 53, TimeSpan.FromHours(-6)), result.QuickTimeWithOffset);
    }

    [Fact]
    public void QuickTime_CreationDateAsDateTime_IsNotOffsetButFallsBackToUtc()
    {
        var instant = new DateTime(2024, 3, 8, 23, 27, 53, DateTimeKind.Utc);
        var qt = new QuickTimeMetadataHeaderDirectory();
        qt.Set(QuickTimeMetadataHeaderDirectory.TagCreationDate, instant.ToLocalTime());

        var result = MetadataReader.FromDirectories([qt]);

        Assert.Null(result.QuickTimeWithOffset);
        Assert.Equal(instant, result.QuickTimeUtc);
    }

    [Fact]
    public void QuickTime_CreationDateStringWithoutOffset_IsIgnored()
    {
        var qt = new QuickTimeMetadataHeaderDirectory();
        qt.Set(QuickTimeMetadataHeaderDirectory.TagCreationDate, "2024-03-08T17:27:53");

        Assert.Null(MetadataReader.FromDirectories([qt]).QuickTimeWithOffset);
    }

    [Fact]
    public void QuickTime_MovieHeaderCreated_IsUtc()
    {
        var header = new QuickTimeMovieHeaderDirectory();
        header.Set(QuickTimeMovieHeaderDirectory.TagCreated, new DateTime(2024, 3, 8, 23, 27, 54, DateTimeKind.Unspecified));

        var result = MetadataReader.FromDirectories([header]);

        Assert.Equal(new DateTime(2024, 3, 8, 23, 27, 54), result.QuickTimeUtc);
    }

    [Fact]
    public void UserComment_Screenshot_SetsTag()
    {
        var sub = new ExifSubIfdDirectory();
        sub.Set(ExifDirectoryBase.TagUserComment, System.Text.Encoding.ASCII.GetBytes("ASCII\0\0\0Screenshot"));

        var result = MetadataReader.FromDirectories([sub]);

        Assert.True(result.ScreenshotTag);
    }

    [Fact]
    public void NoScreenshotMarkers_TagIsFalse()
    {
        var result = MetadataReader.FromDirectories([new ExifSubIfdDirectory()]);

        Assert.False(result.ScreenshotTag);
    }

    [Fact]
    public void Read_UnreadableFile_ReturnsEmpty()
    {
        using var dir = new TempDir();
        var path = Path.Combine(dir.Path, "junk.heic");
        File.WriteAllBytes(path, Random.Shared.GetItems<byte>(Enumerable.Range(0, 256).Select(i => (byte)i).ToArray(), 4096));

        var result = new MetadataReader().Read(path);

        Assert.Equal(MediaMetadata.Unreadable, result);
        Assert.True(result.ReadFailed);
        Assert.Equal(MediaMetadata.Empty, result with { ReadFailed = false });
    }

    [Fact]
    public void Read_MissingFile_ReturnsUnreadable()
    {
        Assert.True(new MetadataReader().Read(@"C:\does\not\exist.jpg").ReadFailed);
    }

    [Fact]
    public void Empty_IsNotAFailedRead()
    {
        Assert.False(MediaMetadata.Empty.ReadFailed);
    }
}
