using Shoebox.Core.Grouping;
using Shoebox.Core.Model;
using Shoebox.Core.Options;
using Shoebox.Core.Tests.TestSupport;

namespace Shoebox.Core.Tests.Grouping;

public class EventGrouperTests
{
    private static readonly GeoPoint Istanbul = new(41.0082, 28.9784);
    private static readonly GeoPoint NearIstanbul = new(41.05, 29.02);
    private static readonly GeoPoint EightyKmNorthOfIstanbul = new(41.0082 + 0.72, 28.9784);
    private static readonly GeoPoint Ankara = new(39.9334, 32.8597);
    private static readonly GeoPoint Columbia = new(38.9517, -92.3341);

    private static readonly Place IstanbulPlace = new("Istanbul", null, "Türkiye");
    private static readonly Place AnkaraPlace = new("Ankara", null, "Türkiye");
    private static readonly Place ColumbiaPlace = new("Columbia", "Missouri", "United States");

    private static readonly EventGrouper Grouper = new(ShoeboxOptions.Default);

    private static readonly IReadOnlyDictionary<string, string> NoAssignments = new Dictionary<string, string>();

    private static GroupingResult Group(params MediaItem[] items) =>
        Grouper.Group(items, [], NoAssignments);

    private static DateTime At(int year, int month, int day, int hour, int minute = 0) =>
        new(year, month, day, hour, minute, 0);

    [Fact]
    public void TimeGap_SplitsEvents()
    {
        var split = Group(
            Items.Photo("A.HEIC", At(2026, 6, 10, 10), Istanbul, IstanbulPlace),
            Items.Photo("B.HEIC", At(2026, 6, 10, 17), Istanbul, IstanbulPlace));
        var joined = Group(
            Items.Photo("A.HEIC", At(2026, 6, 10, 10), Istanbul, IstanbulPlace),
            Items.Photo("B.HEIC", At(2026, 6, 10, 15, 59), Istanbul, IstanbulPlace));

        Assert.Equal(2, split.Events.Count);
        Assert.Single(joined.Events);
    }

    [Fact]
    public void DistanceGap_SplitsEvents()
    {
        var result = Group(
            Items.Photo("A.HEIC", At(2026, 6, 10, 10), Istanbul),
            Items.Photo("B.HEIC", At(2026, 6, 10, 11), EightyKmNorthOfIstanbul));

        Assert.Equal(2, result.Events.Count);
    }

    [Fact]
    public void NoGps_JoinsEventByTime()
    {
        var result = Group(
            Items.Photo("A.HEIC", At(2026, 6, 10, 12), Istanbul, IstanbulPlace),
            Items.Photo("B.HEIC", At(2026, 6, 10, 14), Istanbul, IstanbulPlace),
            Items.Photo("C.HEIC", At(2026, 6, 10, 13)));

        var ev = Assert.Single(result.Events);
        Assert.Equal(["A.HEIC", "C.HEIC", "B.HEIC"], ev.Items.Select(i => Path.GetFileName(i.File.Path)));
    }

    [Fact]
    public void NoGps_Alone_GoesUnknown()
    {
        var result = Group(Items.Photo("A.HEIC", At(2026, 6, 10, 12)));

        var ev = Assert.Single(result.Events);
        Assert.EndsWith("Unknown", ev.Folder);
        Assert.Null(ev.PlaceLabel);
    }

    [Fact]
    public void MonthBoundary_UsesStartMonth()
    {
        var start = At(2026, 6, 28, 8);
        var end = At(2026, 7, 3, 20);
        var photos = new List<MediaItem>();
        for (var (t, n) = (start, 0); t <= end; t = t.AddHours(5), n++)
            photos.Add(Items.Photo($"IMG_{n}.HEIC", t, Istanbul, IstanbulPlace));

        var result = Group([.. photos]);

        var ev = Assert.Single(result.Events);
        Assert.Equal("2026/2026-06 Istanbul, Türkiye", ev.Folder);
        Assert.Equal(start, ev.Start);
        Assert.Equal(photos[^1].TakenLocal, ev.End);
    }

    [Fact]
    public void NameIsMostFrequentPlace()
    {
        var photos = Enumerable.Range(0, 7)
            .Select(i => Items.Photo(
                $"IMG_{i}.HEIC",
                At(2026, 6, 10, 10).AddMinutes(10 * i),
                Istanbul,
                i is 0 or 3 ? AnkaraPlace : IstanbulPlace))
            .ToArray();

        var result = Group(photos);

        var ev = Assert.Single(result.Events);
        Assert.Equal("Istanbul, Türkiye", ev.PlaceLabel);
        Assert.Equal("2026/2026-06 Istanbul, Türkiye", ev.Folder);
    }

    [Fact]
    public void NameTie_GoesToEarliestItem()
    {
        var result = Group(
            Items.Photo("A.HEIC", At(2026, 6, 10, 10), Istanbul, AnkaraPlace),
            Items.Photo("B.HEIC", At(2026, 6, 10, 11), Istanbul, IstanbulPlace));

        Assert.Equal("Ankara, Türkiye", Assert.Single(result.Events).PlaceLabel);
    }

    [Fact]
    public void HomeEventsShareFolder()
    {
        var result = Group(
            Items.Photo("A.HEIC", At(2026, 6, 5, 10), Columbia, ColumbiaPlace),
            Items.Photo("B.HEIC", At(2026, 6, 20, 10), Columbia, ColumbiaPlace));

        Assert.Equal(2, result.Events.Count);
        Assert.Equal(result.Events[0].Folder, result.Events[1].Folder);
        Assert.Equal("2026/2026-06 Columbia, United States", result.Events[0].Folder);
        Assert.NotEqual(result.Events[0].Id, result.Events[1].Id);
    }

    [Fact]
    public void LivePhotoPair_StaysTogether()
    {
        var result = Group(
            Items.Photo("IMG_1.HEIC", At(2026, 6, 10, 12), Istanbul, IstanbulPlace),
            Items.Video("IMG_1.MOV", At(2026, 6, 10, 20)));

        var ev = Assert.Single(result.Events);
        Assert.Equal(2, ev.Items.Count);
        Assert.Equal("2026/2026-06 Istanbul, Türkiye", ev.Folder);
    }

    [Fact]
    public void LivePhotoPair_TakesStillImagesEvent_EvenWhenVideoComesFirst()
    {
        var result = Group(
            Items.Photo("X.HEIC", At(2026, 6, 10, 8), Ankara, AnkaraPlace),
            Items.Video("IMG_1.MOV", At(2026, 6, 10, 9), Ankara),
            Items.Photo("IMG_1.HEIC", At(2026, 6, 10, 18), Istanbul, IstanbulPlace));

        Assert.Equal(2, result.Events.Count);
        var istanbul = Assert.Single(result.Events, e => e.PlaceLabel == "Istanbul, Türkiye");
        Assert.Equal(["IMG_1.MOV", "IMG_1.HEIC"], istanbul.Items.Select(i => Path.GetFileName(i.File.Path)));
    }

    [Fact]
    public void Screenshots_NotInEvents()
    {
        var shot = Items.Screenshot("IMG_9.PNG", At(2025, 3, 1, 9));

        var result = Group(
            shot,
            Items.Photo("A.HEIC", At(2025, 3, 1, 10), Istanbul, IstanbulPlace));

        Assert.Equal([shot], result.ScreenshotsByYear[2025]);
        Assert.DoesNotContain(result.Events, e => e.Items.Contains(shot));
    }

    [Fact]
    public void NewPhotos_JoinExistingEvent_AcrossNewYear()
    {
        var id = Guid.NewGuid();
        var existing = new ExistingEvent(
            id, "2025/2025-12 Istanbul, Türkiye", At(2025, 12, 31, 18), At(2026, 1, 1, 2), Istanbul);
        var photo = Items.Photo("A.HEIC", At(2026, 1, 1, 5), NearIstanbul, IstanbulPlace);

        var result = Grouper.Group([photo], [existing], NoAssignments);

        var ev = Assert.Single(result.Events);
        Assert.Equal(id, ev.Id);
        Assert.True(ev.IsExisting);
        Assert.Equal("2025/2025-12 Istanbul, Türkiye", ev.Folder);
        Assert.Equal(At(2025, 12, 31, 18), ev.Start);
        Assert.Equal(At(2026, 1, 1, 5), ev.End);
        Assert.Equal([photo], ev.Items);
    }

    [Fact]
    public void NoGps_JoinsExistingEventByTime()
    {
        var existing = new ExistingEvent(
            Guid.NewGuid(), "2026/2026-06 Istanbul, Türkiye", At(2026, 6, 10, 10), At(2026, 6, 10, 14), Istanbul);

        var result = Grouper.Group([Items.Photo("A.HEIC", At(2026, 6, 10, 19))], [existing], NoAssignments);

        Assert.Equal(existing.Id, Assert.Single(result.Events).Id);
    }

    [Fact]
    public void ExistingEvent_TooFarAway_IsNotJoined()
    {
        var existing = new ExistingEvent(
            Guid.NewGuid(), "2026/2026-06 Istanbul, Türkiye", At(2026, 6, 10, 10), At(2026, 6, 10, 14), Istanbul);

        var result = Grouper.Group(
            [Items.Photo("A.HEIC", At(2026, 6, 10, 15), Ankara, AnkaraPlace)], [existing], NoAssignments);

        var ev = Assert.Single(result.Events);
        Assert.False(ev.IsExisting);
        Assert.Equal("2026/2026-06 Ankara, Türkiye", ev.Folder);
    }

    [Fact]
    public void ExistingEvent_WithNothingNew_IsNotReturned()
    {
        var existing = new ExistingEvent(
            Guid.NewGuid(), "2026/2026-06 Istanbul, Türkiye", At(2026, 6, 10, 10), At(2026, 6, 10, 14), Istanbul);

        var result = Grouper.Group([], [existing], NoAssignments);

        Assert.Empty(result.Events);
    }

    [Fact]
    public void AssignedFolder_Wins()
    {
        var photo = Items.Photo("A.HEIC", At(2026, 6, 10, 12), Istanbul, IstanbulPlace);
        var assigned = new Dictionary<string, string> { [photo.File.Path] = "2025/2025-03 Ankara, Türkiye" };

        var result = Grouper.Group([photo], [], assigned);

        var ev = Assert.Single(result.Events);
        Assert.Equal("2025/2025-03 Ankara, Türkiye", ev.Folder);
        Assert.True(ev.IsExisting);
        Assert.Equal(photo.TakenLocal, ev.Start);
        Assert.Equal(photo.TakenLocal, ev.End);
    }

    [Fact]
    public void AssignedFolder_UsesExistingEventWithThatFolder()
    {
        var existing = new ExistingEvent(
            Guid.NewGuid(), "2025/2025-03 Ankara, Türkiye", At(2025, 3, 1, 10), At(2025, 3, 1, 14), Ankara);
        var photo = Items.Photo("A.HEIC", At(2026, 6, 10, 12), Istanbul, IstanbulPlace);
        var assigned = new Dictionary<string, string> { [photo.File.Path] = existing.Folder };

        var result = Grouper.Group([photo], [existing], assigned);

        Assert.Equal(existing.Id, Assert.Single(result.Events).Id);
    }

    [Fact]
    public void AssignedScreenshotFolder_GoesToThatYear()
    {
        var photo = Items.Photo("A.HEIC", At(2026, 6, 10, 12), Istanbul, IstanbulPlace);
        var assigned = new Dictionary<string, string> { [photo.File.Path] = FolderNamer.ScreenshotFolder(2024) };

        var result = Grouper.Group([photo], [], assigned);

        Assert.Empty(result.Events);
        Assert.Equal([photo], result.ScreenshotsByYear[2024]);
    }

    [Fact]
    public void Events_AreOrderedByStart()
    {
        var result = Group(
            Items.Photo("B.HEIC", At(2026, 6, 20, 10), Ankara, AnkaraPlace),
            Items.Photo("A.HEIC", At(2026, 6, 5, 10), Istanbul, IstanbulPlace));

        Assert.Equal(["Istanbul, Türkiye", "Ankara, Türkiye"], result.Events.Select(e => e.PlaceLabel));
    }
}
