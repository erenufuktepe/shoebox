using Shoebox.Core.Model;

namespace Shoebox.Core.Grouping;

internal sealed class EventBuilder
{
    private const string UnknownLabel = "Unknown";

    private double _latSum;
    private double _lonSum;
    private int _pointCount;
    private bool _hasSpan;

    private EventBuilder(PhotoEvent photoEvent) => Event = photoEvent;

    public PhotoEvent Event { get; }

    public DateTime Start => Event.Start;

    public DateTime End => Event.End;

    public bool IsEmpty => Event.Items.Count == 0;

    public static EventBuilder New() => new(new PhotoEvent { Id = Guid.NewGuid() });

    public static EventBuilder ForFolder(string folder) =>
        new(new PhotoEvent { Id = Guid.NewGuid(), Folder = folder, IsExisting = true });

    public static EventBuilder FromExisting(ExistingEvent existing)
    {
        var builder = new EventBuilder(new PhotoEvent
        {
            Id = existing.Id,
            Folder = existing.Folder,
            Start = existing.Start,
            End = existing.End,
            IsExisting = true
        });
        builder._hasSpan = true;
        if (existing.Centroid is { } centroid)
            builder.AddPoint(centroid);
        return builder;
    }

    public bool Covers(DateTime time, TimeSpan gap) =>
        _hasSpan && time >= Start - gap && time <= End + gap;

    public bool IsWithin(GeoPoint point, double km) =>
        Event.Centroid is { } centroid && centroid.DistanceKm(point) <= km;

    public void Add(MediaUnit unit) => Add(unit.Items, unit.Location);

    public void Add(IReadOnlyList<MediaItem> items, GeoPoint? location)
    {
        foreach (var item in items)
        {
            Event.Items.Add(item);
            ExtendSpan(item.TakenLocal);
        }
        if (location is { } point)
            AddPoint(point);
    }

    public PhotoEvent Build()
    {
        Event.Items.Sort((a, b) => a.TakenLocal.CompareTo(b.TakenLocal));
        if (Event.IsExisting)
        {
            Event.PlaceLabel = LabelFromFolder(Event.Folder);
        }
        else
        {
            Event.PlaceLabel = MostFrequentLabel(Event.Items);
            Event.Folder = FolderNamer.EventFolder(Event.Start, Event.PlaceLabel);
        }
        return Event;
    }

    private void ExtendSpan(DateTime time)
    {
        if (!_hasSpan)
        {
            Event.Start = Event.End = time;
            _hasSpan = true;
            return;
        }
        if (time < Event.Start) Event.Start = time;
        if (time > Event.End) Event.End = time;
    }

    private void AddPoint(GeoPoint point)
    {
        _latSum += point.Lat;
        _lonSum += point.Lon;
        _pointCount++;
        Event.Centroid = new GeoPoint(_latSum / _pointCount, _lonSum / _pointCount);
    }

    private static string? MostFrequentLabel(IEnumerable<MediaItem> items) =>
        items.Where(i => i.Place is not null)
            .GroupBy(i => i.Place!.Label, StringComparer.Ordinal)
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Min(i => i.TakenLocal))
            .Select(g => g.Key)
            .FirstOrDefault();

    private static string? LabelFromFolder(string folder)
    {
        var name = folder[(folder.LastIndexOf('/') + 1)..];
        var space = name.IndexOf(' ');
        var label = space < 0 ? null : name[(space + 1)..];
        return label is null or UnknownLabel ? null : label;
    }
}
