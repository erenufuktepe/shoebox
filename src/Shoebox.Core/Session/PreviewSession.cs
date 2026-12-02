using Shoebox.Core.Grouping;
using Shoebox.Core.Index;
using Shoebox.Core.Model;
using Shoebox.Core.Options;

namespace Shoebox.Core.Session;

public sealed class PreviewSession
{
    private readonly List<PhotoEvent> _events;
    private readonly Dictionary<int, List<MediaItem>> _screenshots;
    private readonly IReadOnlySet<string> _onDrive;
    private readonly DriveLocks _locks;

    internal PreviewSession(
        string source,
        string target,
        ShoeboxOptions options,
        GroupingResult grouping,
        IReadOnlyList<string> notDownloaded,
        IReadOnlyList<IndexedFile> dropped,
        IReadOnlySet<string> onDrive,
        DriveLocks locks,
        IReadOnlyList<string> ignored,
        int metadataUnreadable)
    {
        Source = source;
        Target = target;
        Options = options;
        NotDownloaded = notDownloaded;
        Dropped = dropped;
        Ignored = ignored;
        MetadataUnreadable = metadataUnreadable;
        Scanned = grouping.Events.Sum(e => e.Items.Count) + grouping.ScreenshotsByYear.Values.Sum(l => l.Count)
            + notDownloaded.Count + ignored.Count;
        _onDrive = onDrive;
        _locks = locks;
        _events = grouping.Events.OrderBy(e => e.Start).ToList();
        _screenshots = grouping.ScreenshotsByYear.ToDictionary(p => p.Key, p => p.Value.ToList());
        Result = new GroupingResult(_events, _screenshots);
    }

    public string Source { get; }

    public string Target { get; }

    public ShoeboxOptions Options { get; }

    public GroupingResult Result { get; }

    public IReadOnlyList<string> NotDownloaded { get; }

    public IReadOnlyList<IndexedFile> Dropped { get; }

    public IReadOnlyList<string> Ignored { get; }

    public int MetadataUnreadable { get; }

    public int Scanned { get; }

    public bool IsOnDrive(MediaItem item) => _onDrive.Contains(item.File.Path);

    public bool IsLocked(Guid eventId) => IsLocked(FindEvent(eventId));

    private bool IsLocked(PhotoEvent e) =>
        e.Items.Any(IsOnDrive) || _locks.HasEvent(e.Id) || (!e.IsExisting && _locks.HasFolder(e.Folder));

    public void RenamePlace(Guid eventId, string placeLabel)
    {
        var e = FindEvent(eventId);
        if (IsLocked(e))
            throw new InvalidOperationException($"{e.Folder} is already on the drive, so its name cannot change.");
        e.PlaceLabel = placeLabel;
        e.Folder = FolderNamer.EventFolder(e.Start, placeLabel);
    }

    public void MoveItems(IEnumerable<string> sourcePaths, Guid targetEventId)
    {
        var target = FindEvent(targetEventId);
        AddToEvent(target, Take(sourcePaths, target));
    }

    public Guid AssignPlace(IEnumerable<string> sourcePaths, string placeLabel)
    {
        var created = new PhotoEvent { Id = Guid.NewGuid(), PlaceLabel = placeLabel };
        var items = Take(sourcePaths, created);
        _events.Add(created);
        AddToEvent(created, items);
        return created.Id;
    }

    public void MoveToScreenshots(IEnumerable<string> sourcePaths)
    {
        foreach (var item in Take(sourcePaths, destination: null))
        {
            if (!_screenshots.TryGetValue(item.TakenLocal.Year, out var list))
                _screenshots[item.TakenLocal.Year] = list = [];
            list.Add(item);
            list.Sort(ItemOrder.Instance);
        }
    }

    public void MoveOutOfScreenshots(IEnumerable<string> sourcePaths, Guid targetEventId)
    {
        var paths = sourcePaths.ToList();
        var screenshots = _screenshots.Values.SelectMany(l => l).Select(i => i.File.Path)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var outside = paths.FirstOrDefault(p => !screenshots.Contains(p));
        if (outside is not null)
            throw new ArgumentException($"{outside} is not in Screenshots.", nameof(sourcePaths));
        MoveItems(paths, targetEventId);
    }

    private PhotoEvent FindEvent(Guid id) =>
        _events.FirstOrDefault(e => e.Id == id)
        ?? throw new ArgumentException($"No event with id {id} in this preview.", nameof(id));

    private List<MediaItem> Take(IEnumerable<string> sourcePaths, PhotoEvent? destination)
    {
        var selected = Selection(sourcePaths);
        foreach (var item in selected)
        {
            if (IsOnDrive(item))
                throw new InvalidOperationException($"{item.File.Path} is already on the drive, so it cannot move.");
        }

        var locked = _events.FirstOrDefault(e => e != destination && IsLocked(e) && e.Items.Any(selected.Contains));
        if (locked is not null)
            throw new InvalidOperationException($"{locked.Folder} is already on the drive, so its items cannot move out.");

        foreach (var e in _events.ToList())
        {
            if (e == destination) continue;
            if (e.Items.RemoveAll(selected.Contains) == 0) continue;
            if (e.Items.Count == 0) _events.Remove(e);
            else Refresh(e);
        }

        foreach (var (year, list) in _screenshots.ToList())
        {
            list.RemoveAll(selected.Contains);
            if (list.Count == 0) _screenshots.Remove(year);
        }

        return selected.Where(i => destination is null || !destination.Items.Contains(i)).ToList();
    }

    private HashSet<MediaItem> Selection(IEnumerable<string> sourcePaths)
    {
        var all = _events.SelectMany(e => e.Items).Concat(_screenshots.Values.SelectMany(l => l)).ToList();
        var byPath = all.ToDictionary(i => i.File.Path, StringComparer.OrdinalIgnoreCase);
        var picked = new HashSet<MediaItem>();
        foreach (var path in sourcePaths)
        {
            if (!byPath.TryGetValue(path, out var item))
                throw new ArgumentException($"{path} is not in this preview.", nameof(sourcePaths));
            picked.Add(item);
        }
        if (picked.Count == 0)
            throw new ArgumentException("Select at least one item.", nameof(sourcePaths));
        return PairUnits.Build(all).Where(u => u.Items.Any(picked.Contains)).SelectMany(u => u.Items).ToHashSet();
    }

    private void AddToEvent(PhotoEvent target, List<MediaItem> items)
    {
        target.Items.AddRange(items);
        target.Items.Sort(ItemOrder.Instance);
        Refresh(target);
        _events.Sort((a, b) => a.Start.CompareTo(b.Start));
    }

    private static void Refresh(PhotoEvent e)
    {
        var first = e.Items.Min(i => i.TakenLocal);
        var last = e.Items.Max(i => i.TakenLocal);
        if (e.IsExisting)
        {
            if (first < e.Start) e.Start = first;
            if (last > e.End) e.End = last;
            return;
        }

        e.Start = first;
        e.End = last;
        var points = e.Items.Where(i => i.Meta.Location is not null).Select(i => i.Meta.Location!.Value).ToList();
        e.Centroid = points.Count == 0
            ? null
            : new GeoPoint(points.Average(p => p.Lat), points.Average(p => p.Lon));
        e.Folder = FolderNamer.EventFolder(e.Start, e.PlaceLabel);
    }
}
