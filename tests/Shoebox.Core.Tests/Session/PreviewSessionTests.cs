using Shoebox.Core.Grouping;
using Shoebox.Core.Model;
using Shoebox.Core.Options;
using Shoebox.Core.Session;
using Shoebox.Core.Tests.TestSupport;

namespace Shoebox.Core.Tests.Session;

public class PreviewSessionTests
{
    private static readonly DateTime T = new(2026, 7, 4, 10, 0, 0);
    private static readonly Place Istanbul = new("Istanbul", null, "Türkiye");

    private static PhotoEvent Event(string? label, bool existing, params MediaItem[] items)
    {
        var start = items.Min(i => i.TakenLocal);
        var e = new PhotoEvent
        {
            Start = start,
            End = items.Max(i => i.TakenLocal),
            PlaceLabel = label,
            Folder = FolderNamer.EventFolder(start, label),
            IsExisting = existing,
        };
        e.Items.AddRange(items);
        return e;
    }

    private static PreviewSession Session(
        IEnumerable<PhotoEvent> events,
        Dictionary<int, List<MediaItem>>? screenshots = null,
        params string[] onDrive) =>
        Session(events, screenshots, DriveLocks.None, onDrive);

    private static PreviewSession Session(
        IEnumerable<PhotoEvent> events,
        Dictionary<int, List<MediaItem>>? screenshots,
        DriveLocks locks,
        params string[] onDrive) =>
        new(@"C:\Source", @"D:\Target", ShoeboxOptions.Default,
            new GroupingResult(events.ToList(), screenshots ?? new Dictionary<int, List<MediaItem>>()),
            [], [], new HashSet<string>(onDrive, StringComparer.OrdinalIgnoreCase), locks, [], 0);

    private static string P(string name) => Path.Combine(Items.DefaultDirectory, name);

    [Fact]
    public void RenamePlace_ChangesFolder()
    {
        var e = Event("Istanbul, Türkiye", false, Items.Photo("IMG_0001.JPG", T, place: Istanbul));
        var session = Session([e]);

        session.RenamePlace(e.Id, "Cappadocia, Türkiye");

        var renamed = Assert.Single(session.Result.Events);
        Assert.Equal("Cappadocia, Türkiye", renamed.PlaceLabel);
        Assert.Equal("2026/2026-07 Cappadocia, Türkiye", renamed.Folder);
    }

    [Fact]
    public void AssignPlace_CreatesEvent_FromUnknown()
    {
        var a = Items.Photo("IMG_0001.JPG", T);
        var b = Items.Photo("IMG_0002.JPG", T.AddHours(1));
        var c = Items.Photo("IMG_0003.JPG", T.AddHours(2));
        var unknown = Event(null, false, a, b, c);
        var session = Session([unknown]);

        var id = session.AssignPlace([P("IMG_0002.JPG"), P("IMG_0003.JPG")], "Paris, France");

        Assert.Equal(2, session.Result.Events.Count);
        var created = session.Result.Events.Single(e => e.Id == id);
        Assert.False(created.IsExisting);
        Assert.Equal(T.AddHours(1), created.Start);
        Assert.Equal(T.AddHours(2), created.End);
        Assert.Equal("2026/2026-07 Paris, France", created.Folder);
        Assert.Equal([b, c], created.Items);
        Assert.Equal([a], session.Result.Events.Single(e => e.Id == unknown.Id).Items);
    }

    [Fact]
    public void AssignPlace_RemovesEmptiedEvent_AndKeepsPairsTogether()
    {
        var still = Items.Photo("IMG_0001.HEIC", T);
        var motion = Items.Video("IMG_0001.MOV", T);
        var unknown = Event(null, false, still, motion);
        var session = Session([unknown]);

        var id = session.AssignPlace([P("IMG_0001.HEIC")], "Paris, France");

        var only = Assert.Single(session.Result.Events);
        Assert.Equal(id, only.Id);
        Assert.Equal(2, only.Items.Count);
    }

    [Fact]
    public void AssignPlace_DoesNotDragSameNameFromAnotherYear()
    {
        var old = Items.Photo("IMG_1234.JPG", new DateTime(2015, 3, 1, 9, 0, 0));
        var recent = Items.Photo("IMG_1234.HEIC", T);
        var oldEvent = Event(null, false, old);
        var recentEvent = Event(null, false, recent);
        var session = Session([oldEvent, recentEvent]);

        session.AssignPlace([P("IMG_1234.HEIC")], "Paris, France");

        Assert.Equal([old], session.Result.Events.Single(e => e.Id == oldEvent.Id).Items);
        Assert.Equal([recent], session.Result.Events.Single(e => e.PlaceLabel == "Paris, France").Items);
    }

    [Fact]
    public void MoveToScreenshots_AndBack()
    {
        var a = Items.Photo("IMG_0001.JPG", T);
        var b = Items.Photo("IMG_0002.JPG", T.AddHours(1));
        var e = Event(null, false, a, b);
        var session = Session([e]);

        session.MoveToScreenshots([P("IMG_0002.JPG")]);

        Assert.Equal([b], session.Result.ScreenshotsByYear[2026]);
        Assert.Equal([a], session.Result.Events.Single().Items);
        Assert.Equal(T, session.Result.Events.Single().End);

        session.MoveOutOfScreenshots([P("IMG_0002.JPG")], e.Id);

        Assert.False(session.Result.ScreenshotsByYear.ContainsKey(2026));
        Assert.Equal([a, b], session.Result.Events.Single().Items);
        Assert.Equal(T.AddHours(1), session.Result.Events.Single().End);
    }

    [Fact]
    public void MoveItems_BetweenNewEvents()
    {
        var a = Items.Photo("IMG_0001.JPG", T);
        var b = Items.Photo("IMG_0002.JPG", T.AddDays(1));
        var first = Event("Istanbul, Türkiye", false, a);
        var second = Event("Paris, France", false, b);
        var session = Session([first, second]);

        session.MoveItems([P("IMG_0002.JPG")], first.Id);

        var only = Assert.Single(session.Result.Events);
        Assert.Equal([a, b], only.Items);
        Assert.Equal(T.AddDays(1), only.End);
    }

    [Fact]
    public void EventWithItemsOnDrive_RenameRejected()
    {
        var e = Event("Istanbul, Türkiye", true, Items.Photo("IMG_0001.JPG", T));
        var session = Session([e], null, P("IMG_0001.JPG"));

        Assert.Throws<InvalidOperationException>(() => session.RenamePlace(e.Id, "Paris, France"));
        Assert.Equal("2026/2026-07 Istanbul, Türkiye", e.Folder);
    }

    [Fact]
    public void EventWithItemsOnDrive_ItemsCannotLeave()
    {
        var existing = Event("Istanbul, Türkiye", true,
            Items.Photo("IMG_0001.JPG", T), Items.Photo("IMG_0004.JPG", T.AddHours(1)));
        var other = Event(null, false, Items.Photo("IMG_0002.JPG", T.AddDays(3)));
        var session = Session([existing, other], null, P("IMG_0001.JPG"));

        Assert.Throws<InvalidOperationException>(() => session.MoveItems([P("IMG_0004.JPG")], other.Id));
        Assert.Throws<InvalidOperationException>(() => session.AssignPlace([P("IMG_0004.JPG")], "Paris, France"));
        Assert.Throws<InvalidOperationException>(() => session.MoveToScreenshots([P("IMG_0004.JPG")]));
        Assert.Throws<InvalidOperationException>(() => session.MoveItems([P("IMG_0001.JPG")], other.Id));
        Assert.Equal(2, existing.Items.Count);
        Assert.True(session.IsLocked(existing.Id));
    }

    [Fact]
    public void EventWhoseIdIsInTheIndex_IsLocked_WithoutAnyItemOnDrive()
    {
        var e = Event("Istanbul, Türkiye", true, Items.Photo("IMG_0002.JPG", T));
        var session = Session([e], null, new DriveLocks(new HashSet<Guid> { e.Id }, []));

        Assert.True(session.IsLocked(e.Id));
        Assert.Throws<InvalidOperationException>(() => session.RenamePlace(e.Id, "Paris, France"));
    }

    [Fact]
    public void NewEventWithFilesInItsFolder_IsLocked_CaseInsensitively()
    {
        var e = Event("Istanbul, Türkiye", false, Items.Photo("IMG_0002.JPG", T));
        var other = Event("Paris, France", false, Items.Photo("IMG_0003.JPG", T.AddDays(5)));
        var locks = new DriveLocks(new HashSet<Guid>(), ["2026/2026-07 ISTANBUL, türkiye"]);
        var session = Session([e, other], null, locks);

        Assert.True(session.IsLocked(e.Id));
        Assert.False(session.IsLocked(other.Id));
    }

    [Fact]
    public void FolderPrefix_DoesNotLockSiblingFolderWithLongerName()
    {
        var e = Event("Istanbul", false, Items.Photo("IMG_0002.JPG", T));
        var session = Session([e], null, new DriveLocks(new HashSet<Guid>(), ["2026/2026-07 Istanbul Old"]));

        Assert.False(session.IsLocked(e.Id));
    }

    [Fact]
    public void EventKnownToIndexButNothingOnDrive_CanBeRenamedAndEdited()
    {
        var overCap = Event("Istanbul, Türkiye", true,
            Items.Photo("IMG_0001.JPG", T), Items.Photo("IMG_0004.JPG", T.AddHours(1)));
        var other = Event(null, false, Items.Photo("IMG_0002.JPG", T.AddDays(3)));
        var session = Session([overCap, other]);

        session.RenamePlace(overCap.Id, "Cappadocia, Türkiye");
        session.MoveItems([P("IMG_0004.JPG")], other.Id);

        Assert.False(session.IsLocked(overCap.Id));
        Assert.Equal("2026/2026-07 Cappadocia, Türkiye", overCap.Folder);
        Assert.Single(overCap.Items);
    }

    [Fact]
    public void ExistingEvent_AcceptsItemsNotOnDrive_RejectsItemsOnDrive()
    {
        var existing = Event("Istanbul, Türkiye", true, Items.Photo("IMG_0001.JPG", T));
        var loose = Event(null, false, Items.Photo("IMG_0002.JPG", T.AddDays(3)));
        var copied = Items.Screenshot("IMG_0003.PNG", T.AddDays(4));
        var session = Session([existing, loose], new() { [2026] = [copied] }, P("IMG_0003.PNG"), P("IMG_0001.JPG"));

        Assert.Throws<InvalidOperationException>(() => session.MoveOutOfScreenshots([P("IMG_0003.PNG")], existing.Id));

        session.MoveItems([P("IMG_0002.JPG")], existing.Id);

        Assert.Equal(2, existing.Items.Count);
        Assert.Equal("2026/2026-07 Istanbul, Türkiye", existing.Folder);
        Assert.Equal(T.AddDays(3), existing.End);
    }

    [Fact]
    public void UnknownPath_Rejected()
    {
        var e = Event(null, false, Items.Photo("IMG_0001.JPG", T));
        var session = Session([e]);

        Assert.Throws<ArgumentException>(() => session.MoveToScreenshots([P("NOPE.JPG")]));
        Assert.Throws<ArgumentException>(() => session.RenamePlace(Guid.NewGuid(), "Paris, France"));
    }
}
