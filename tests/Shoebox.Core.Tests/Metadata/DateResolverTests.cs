using Shoebox.Core.Metadata;
using Shoebox.Core.Model;

namespace Shoebox.Core.Tests.Metadata;

public class DateResolverTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateResolver Resolver = new(new FixedClock(Now), TimeZoneInfo.Utc);

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static SourceFile File(string name = "IMG_0001.JPG") =>
        new("C:\\src\\" + name, 100, new DateTime(2020, 1, 2, 3, 4, 5), new DateTime(2021, 1, 1, 0, 0, 0, DateTimeKind.Utc));

    private static MediaMetadata Meta(DateTime? exif = null, TimeSpan? offset = null,
        DateTimeOffset? qtOffset = null, DateTime? qtUtc = null) =>
        MediaMetadata.Empty with { ExifLocal = exif, ExifOffset = offset, QuickTimeWithOffset = qtOffset, QuickTimeUtc = qtUtc };

    [Fact]
    public void Exif_WithOffset_Wins()
    {
        var r = Resolver.Resolve(File("20200101_000000.jpg"), Meta(new DateTime(2025, 6, 1, 10, 0, 0), TimeSpan.FromHours(2)));

        Assert.Equal(DateSource.ExifWithOffset, r.Source);
        Assert.Equal(new DateTime(2025, 6, 1, 10, 0, 0), r.Local);
        Assert.Equal(TimeSpan.FromHours(2), r.Offset);
        Assert.False(r.Guessed);
    }

    [Fact]
    public void Exif_WithoutOffset_IsExifLocal()
    {
        var r = Resolver.Resolve(File(), Meta(new DateTime(2025, 6, 1, 10, 0, 0)));

        Assert.Equal(DateSource.ExifLocal, r.Source);
        Assert.Null(r.Offset);
    }

    [Fact]
    public void QuickTimeOffset_UsedForVideo()
    {
        var qt = new DateTimeOffset(2025, 7, 4, 18, 30, 0, TimeSpan.FromHours(-5));
        var r = Resolver.Resolve(File("a.mov"), Meta(qtOffset: qt, qtUtc: qt.UtcDateTime));

        Assert.Equal(DateSource.QuickTimeWithOffset, r.Source);
        Assert.Equal(new DateTime(2025, 7, 4, 18, 30, 0), r.Local);
        Assert.Equal(TimeSpan.FromHours(-5), r.Offset);
    }

    [Fact]
    public void QuickTimeUtc_ConvertedWithPcZone_HasNoOffset()
    {
        var zone = TimeZoneInfo.CreateCustomTimeZone("t", TimeSpan.FromHours(3), "t", "t");
        var resolver = new DateResolver(new FixedClock(Now), zone);

        var r = resolver.Resolve(File("a.mov"), Meta(qtUtc: new DateTime(2025, 7, 4, 12, 0, 0, DateTimeKind.Utc)));

        Assert.Equal(DateSource.QuickTimeUtc, r.Source);
        Assert.Equal(new DateTime(2025, 7, 4, 15, 0, 0), r.Local);
        Assert.Null(r.Offset);
    }

    [Fact]
    public void FileName_Fallback_IsGuessed()
    {
        var r = Resolver.Resolve(File("20260704_153012.jpg"), Meta());

        Assert.Equal(DateSource.FileName, r.Source);
        Assert.Equal(new DateTime(2026, 7, 4, 15, 30, 12), r.Local);
        Assert.True(r.Guessed);
    }

    [Fact]
    public void CreationTime_LastFallback_IsGuessed()
    {
        var r = Resolver.Resolve(File(), Meta());

        Assert.Equal(DateSource.FileCreated, r.Source);
        Assert.Equal(new DateTime(2020, 1, 2, 3, 4, 5), r.Local);
        Assert.True(r.Guessed);
    }

    [Fact]
    public void AbsurdExifDate_FallsThrough()
    {
        var r = Resolver.Resolve(File(), Meta(new DateTime(1970, 1, 1)));

        Assert.NotEqual(DateSource.ExifLocal, r.Source);
    }

    [Fact]
    public void ZeroQuickTimeHeader_FallsThrough()
    {
        var r = Resolver.Resolve(File(), Meta(qtUtc: new DateTime(1904, 1, 1, 0, 0, 0, DateTimeKind.Utc)));

        Assert.Equal(DateSource.FileCreated, r.Source);
    }

    [Fact]
    public void FutureDate_FallsThrough()
    {
        var r = Resolver.Resolve(File(), Meta(Now.DateTime.AddDays(3)));

        Assert.NotEqual(DateSource.ExifLocal, r.Source);
    }

    [Fact]
    public void FixUtcOnly_TakesNeighbourOffset()
    {
        var gps = new GeoPoint(41.0, 29.0);
        var video = new ResolvedDate(new DateTime(2025, 7, 4, 12, 0, 0), null, DateSource.QuickTimeUtc);
        var photo = new ResolvedDate(new DateTime(2025, 7, 4, 15, 30, 0), TimeSpan.FromHours(3), DateSource.ExifWithOffset);

        var fixedItems = Resolver.FixUtcOnly([(video, gps), (photo, gps)]);

        Assert.Equal(2, fixedItems.Count);
        Assert.Equal(new DateTime(2025, 7, 4, 15, 0, 0), fixedItems[0].Local);
        Assert.Equal(TimeSpan.FromHours(3), fixedItems[0].Offset);
        Assert.Equal(photo, fixedItems[1]);
    }

    [Fact]
    public void FixUtcOnly_WithoutLocationOrNeighbour_LeavesItemUnchanged()
    {
        var gps = new GeoPoint(41.0, 29.0);
        var video = new ResolvedDate(new DateTime(2025, 7, 4, 12, 0, 0), null, DateSource.QuickTimeUtc);
        var photo = new ResolvedDate(new DateTime(2025, 7, 4, 15, 30, 0), TimeSpan.FromHours(3), DateSource.ExifWithOffset);

        var noLocation = Resolver.FixUtcOnly([(video, null), (photo, gps)]);
        var noNeighbour = Resolver.FixUtcOnly([(video, gps)]);

        Assert.Equal(video, noLocation[0]);
        Assert.Equal(video, noNeighbour[0]);
    }

    [Fact]
    public void FileName_NonAsciiDigits_AreNotADate()
    {
        var r = Resolver.Resolve(File("2024٠١٠١_120000.jpg"), Meta());

        Assert.Equal(DateSource.FileCreated, r.Source);
    }
}
