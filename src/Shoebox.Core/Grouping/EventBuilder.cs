using Shoebox.Core.Model;

namespace Shoebox.Core.Grouping;

internal sealed class EventBuilder
{
    private const string UnknownLabel = "Unknown";

    private readonly MatchArea _match = new();
    private bool _hasSpan;

    private EventBuilder(PhotoEvent photoEvent) => Event = photoEvent;

    public PhotoEvent Event { get; }

    public DateTime Start => Event.Start;

    public DateTime MatchEnd => _match.End;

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
            Centroid = existing.Centroid,
            IsExisting = true
        });
        builder._hasSpan = true;
        builder._match.Extend(existing.Start);
        builder._match.Extend(existing.End);
        if (existing.Centroid is { } centroid)
            builder._match.AddPoint(centroid);
        return builder;
    }

    public bool Covers(DateTime time, TimeSpan gap) => _match.Covers(time, gap);

    public bool IsWithin(GeoPoint point, double km) =>
        _match.Centroid is { } centroid && centroid.DistanceKm(point) <= km;

    public void Join(MediaUnit unit)
    {
        foreach (var item in unit.Items)
        {
            AddItem(item);
            _match.Extend(item.TakenLocal);
        }
        if (unit.Location is { } point)
        {
            _match.AddPoint(point);
            Event.Centroid = _match.Centroid;
        }
    }

    public void Assign(IEnumerable<MediaItem> items)
    {
        foreach (var item in items)
            AddItem(item);
    }

    public PhotoEvent Build()
    {
        Event.Items.Sort(ItemOrder.Instance);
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

    private void AddItem(MediaItem item)
    {
        Event.Items.Add(item);
        if (!_hasSpan)
        {
            Event.Start = Event.End = item.TakenLocal;
            _hasSpan = true;
            return;
        }
        if (item.TakenLocal < Event.Start) Event.Start = item.TakenLocal;
        if (item.TakenLocal > Event.End) Event.End = item.TakenLocal;
    }

    private static string? MostFrequentLabel(IEnumerable<MediaItem> items) =>
        items.Where(i => i.Place is not null)
            .GroupBy(i => i.Place!.Label, StringComparer.Ordinal)
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Min(ItemOrder.Instance)!, ItemOrder.Instance)
            .ThenBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => g.Key)
            .FirstOrDefault();

    private static string? LabelFromFolder(string folder)
    {
        var name = folder[(folder.LastIndexOf('/') + 1)..];
        var space = name.IndexOf(' ');
        var label = space < 0 ? null : name[(space + 1)..];
        return label is null or UnknownLabel ? null : label;
    }

    private sealed class MatchArea
    {
        private double _latSum;
        private double _lonSum;
        private int _pointCount;
        private bool _hasSpan;

        public DateTime Start { get; private set; }

        public DateTime End { get; private set; }

        public GeoPoint? Centroid => _pointCount == 0 ? null : new GeoPoint(_latSum / _pointCount, _lonSum / _pointCount);

        public bool Covers(DateTime time, TimeSpan gap) =>
            _hasSpan && time >= Start - gap && time <= End + gap;

        public void Extend(DateTime time)
        {
            if (!_hasSpan)
            {
                Start = End = time;
                _hasSpan = true;
                return;
            }
            if (time < Start) Start = time;
            if (time > End) End = time;
        }

        public void AddPoint(GeoPoint point)
        {
            _latSum += point.Lat;
            _lonSum += point.Lon;
            _pointCount++;
        }
    }
}
