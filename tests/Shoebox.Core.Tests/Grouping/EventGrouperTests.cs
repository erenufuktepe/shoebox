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
    public void SameFileNameYearsApart_LandInSeparateEvents()
    {
        var result = Group(
            Items.Photo("IMG_1234.JPG", At(2015, 3, 1, 9), Istanbul, IstanbulPlace),
            Items.Photo("IMG_1234.HEIC", At(2021, 8, 14, 10), Columbia, ColumbiaPlace));

        Assert.Equal(["2015/2015-03 Istanbul, Türkiye", "2021/2021-08 Columbia, United States"],
            result.Events.Select(e => e.Folder));
        Assert.All(result.Events, e => Assert.Single(e.Items));
    }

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
            Items.Video("IMG_1.MOV", At(2026, 6, 10, 12).AddSeconds(2), Ankara));

        var ev = Assert.Single(result.Events);
        Assert.Equal(2, ev.Items.Count);
        Assert.Equal("2026/2026-06 Istanbul, Türkiye", ev.Folder);
    }

    [Fact]
    public void LivePhotoPair_TakesStillImagesEvent_EvenWhenVideoComesFirst()
    {
        var result = Group(
            Items.Photo("X.HEIC", At(2026, 6, 10, 8), Ankara, AnkaraPlace),
            Items.Video("IMG_1.MOV", At(2026, 6, 10, 18).AddSeconds(-2), Ankara),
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

    [Fact]
    public void EqualTimestamps_GroupTheSameInAnyInputOrder()
    {
        var noon = At(2026, 6, 10, 12);
        MediaItem[] items =
        [
            Items.Photo("BURST_1.HEIC", noon, Istanbul, IstanbulPlace),
            Items.Photo("BURST_2.HEIC", noon, Istanbul, AnkaraPlace),
            Items.Photo("BURST_3.HEIC", noon, Istanbul, IstanbulPlace),
            Items.Photo("BURST_4.HEIC", noon, Istanbul, AnkaraPlace),
            Items.Photo("IMG_1.HEIC", noon, Istanbul),
            Items.Video("IMG_1.MOV", noon),
            Items.Photo("IMG_E1.HEIC", noon),
            Items.Photo("ANK_1.HEIC", noon, Ankara, AnkaraPlace),
            Items.Photo("NOGPS_1.HEIC", noon),
            Items.Screenshot("SHOT_1.PNG", noon),
            Items.Screenshot("SHOT_2.PNG", noon)
        ];

        var forward = Grouper.Group(items, [], NoAssignments);
        var reversed = Grouper.Group([.. items.Reverse()], [], NoAssignments);

        Assert.Equal(Describe(forward), Describe(reversed));
    }

    [Fact]
    public void PartlyAssignedPair_GoesWholeToTheAssignedFolder()
    {
        var still = Items.Photo("IMG_1.HEIC", At(2026, 6, 10, 12), Istanbul, IstanbulPlace);
        var video = Items.Video("IMG_1.MOV", At(2026, 6, 10, 12).AddSeconds(30));
        var other = Items.Photo("B.HEIC", At(2026, 6, 10, 20), Columbia, ColumbiaPlace);
        var assigned = new Dictionary<string, string> { [still.File.Path] = "2025/2025-03 Ankara, Türkiye" };

        var result = Grouper.Group([still, video, other], [], assigned);

        var ev = Assert.Single(result.Events, e => e.Folder == "2025/2025-03 Ankara, Türkiye");
        Assert.Equal([still, video], ev.Items);
    }

    [Fact]
    public void PairAssignedToTwoFolders_FollowsTheStill()
    {
        var still = Items.Photo("IMG_1.HEIC", At(2026, 6, 10, 12), Istanbul, IstanbulPlace);
        var video = Items.Video("IMG_1.MOV", At(2026, 6, 10, 12).AddSeconds(-90));
        var assigned = new Dictionary<string, string>
        {
            [video.File.Path] = "2026/2026-06 Unknown",
            [still.File.Path] = "2026/2026-06 Istanbul, Türkiye"
        };

        var result = Grouper.Group([video, still], [], assigned);

        var ev = Assert.Single(result.Events);
        Assert.Equal("2026/2026-06 Istanbul, Türkiye", ev.Folder);
        Assert.Equal([video, still], ev.Items);
    }

    [Fact]
    public void AssignedItem_DoesNotStretchExistingEventsMatchingWindow()
    {
        var existing = new ExistingEvent(
            Guid.NewGuid(), "2025/2025-03 Ankara, Türkiye", At(2025, 3, 1, 10), At(2025, 3, 1, 14), Ankara);
        var moved = Items.Photo("MOVED.HEIC", At(2026, 12, 10, 12), Istanbul, IstanbulPlace);
        var midway = new GeoPoint((Ankara.Lat + Istanbul.Lat) / 2, (Ankara.Lon + Istanbul.Lon) / 2);
        var fresh = Items.Photo("NEW.HEIC", At(2026, 6, 1, 12), midway);
        var assigned = new Dictionary<string, string> { [moved.File.Path] = existing.Folder };

        var result = Grouper.Group([moved, fresh], [existing], assigned);

        Assert.Equal(2, result.Events.Count);
        var onDrive = Assert.Single(result.Events, e => e.Id == existing.Id);
        Assert.Equal([moved], onDrive.Items);
        Assert.Equal(At(2025, 3, 1, 10), onDrive.Start);
        Assert.Equal(At(2026, 12, 10, 12), onDrive.End);
    }

    [Fact]
    public void FolderCreatedFromAssignment_DoesNotAttractUnassignedPhotos()
    {
        var moved = Items.Photo("MOVED.HEIC", At(2026, 6, 10, 12), Istanbul, IstanbulPlace);
        var fresh = Items.Photo("NEW.HEIC", At(2026, 6, 10, 13), Istanbul, IstanbulPlace);
        var assigned = new Dictionary<string, string> { [moved.File.Path] = "2026/2026-06 Istanbul, Türkiye" };

        var result = Grouper.Group([moved, fresh], [], assigned);

        Assert.Equal(2, result.Events.Count);
        Assert.Equal([moved], Assert.Single(result.Events, e => e.IsExisting).Items);
        Assert.Equal([fresh], Assert.Single(result.Events, e => !e.IsExisting).Items);
    }

    private static List<string> Describe(GroupingResult result) =>
        result.Events
            .Select(e => $"{e.Folder} {e.Start:O} {e.End:O} {e.PlaceLabel} {e.Centroid} :: "
                + string.Join(",", e.Items.Select(i => Path.GetFileName(i.File.Path))))
            .Concat(result.ScreenshotsByYear
                .OrderBy(kv => kv.Key)
                .Select(kv => $"{kv.Key} :: " + string.Join(",", kv.Value.Select(i => Path.GetFileName(i.File.Path)))))
            .ToList();

    [Fact]
    public void EveryItem_LandsExactlyOnce()
    {
        var existing = new ExistingEvent(
            Guid.NewGuid(), "2025/2025-03 Ankara, Türkiye", At(2025, 3, 1, 10), At(2025, 3, 1, 14), Ankara);
        var items = new List<MediaItem>
        {
            Items.Photo("IMG_0001.HEIC", At(2025, 3, 1, 11), Ankara, AnkaraPlace),
            Items.Video("IMG_0001.MOV", At(2025, 3, 1, 11).AddSeconds(2)),
            Items.Photo("IMG_E0001.HEIC", At(2025, 3, 1, 11)),
            Items.Photo("IMG_0001.JPG", At(2015, 6, 1, 9), Istanbul, IstanbulPlace),
            Items.Photo("IMG_0002.HEIC", At(2026, 6, 10, 12), Istanbul, IstanbulPlace),
            Items.Video("IMG_0002.MOV", At(2026, 6, 10, 12).AddSeconds(1)),
            Items.Photo("IMG_0003.HEIC", At(2026, 6, 10, 13)),
            Items.Photo("IMG_0004.HEIC", At(2026, 6, 20, 9), Columbia, ColumbiaPlace),
            Items.Screenshot("IMG_0005.PNG", At(2026, 6, 10, 12, 30)),
            Items.Screenshot("IMG_0006.PNG", At(2024, 1, 1, 8)),
            Items.Video("IMG_0006.MOV", At(2024, 1, 1, 8).AddSeconds(1)),
            Items.Photo("IMG_0007.HEIC", At(2026, 7, 1, 8), Istanbul, IstanbulPlace),
            Items.Photo("IMG_0008.HEIC", At(2026, 7, 2, 8)),
        };
        var assigned = new Dictionary<string, string>
        {
            [items[11].File.Path] = "2025/2025-03 Ankara, Türkiye",
            [items[12].File.Path] = "Screenshots/2026",
            [Path.Combine(Items.DefaultDirectory, "gone.HEIC")] = "2020/2020-01 Unknown",
        };

        var result = Grouper.Group(items, [existing], assigned);

        var placed = result.Events.SelectMany(e => e.Items)
            .Concat(result.ScreenshotsByYear.Values.SelectMany(l => l))
            .Select(i => i.File.Path)
            .ToList();
        Assert.Equal(items.Select(i => i.File.Path).Order(StringComparer.Ordinal), placed.Order(StringComparer.Ordinal));
    }
}
