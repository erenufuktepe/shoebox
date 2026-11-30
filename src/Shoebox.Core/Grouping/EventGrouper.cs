using System.Globalization;
using Shoebox.Core.Model;
using Shoebox.Core.Options;

namespace Shoebox.Core.Grouping;

public sealed class EventGrouper(ShoeboxOptions options)
{
    private const string ScreenshotPrefix = "Screenshots/";

    public GroupingResult Group(
        IReadOnlyList<MediaItem> items,
        IReadOnlyList<ExistingEvent> existing,
        IReadOnlyDictionary<string, string> assignedFolders)
    {
        var onDrive = existing.Select(EventBuilder.FromExisting).ToList();
        var screenshots = new Dictionary<int, List<MediaItem>>();
        var loose = new List<MediaItem>();

        foreach (var item in items)
        {
            if (assignedFolders.TryGetValue(item.File.Path, out var folder))
                PlaceAssigned(item, folder, onDrive, screenshots);
            else if (item.IsScreenshot)
                AddScreenshot(screenshots, item.TakenLocal.Year, item);
            else
                loose.Add(item);
        }

        var units = MediaUnit.Build(loose);

        var located = new List<EventBuilder>();
        foreach (var unit in units.Where(u => u.Location is not null))
            (NearestMatch(onDrive, unit) ?? NextLocated(located, unit)).Add(unit);

        var placed = onDrive.Concat(located).ToList();
        var unplaced = new List<EventBuilder>();
        foreach (var unit in units.Where(u => u.Location is null))
            (NearestCovering(placed, unit.Time) ?? NextByTime(unplaced, unit)).Add(unit);

        var events = onDrive.Where(e => !e.IsEmpty)
            .Concat(located)
            .Concat(unplaced)
            .Select(e => e.Build())
            .OrderBy(e => e.Start)
            .ToList();

        foreach (var list in screenshots.Values)
            list.Sort((a, b) => a.TakenLocal.CompareTo(b.TakenLocal));

        return new GroupingResult(events, screenshots);
    }

    private static void PlaceAssigned(
        MediaItem item,
        string folder,
        List<EventBuilder> onDrive,
        Dictionary<int, List<MediaItem>> screenshots)
    {
        if (folder.StartsWith(ScreenshotPrefix, StringComparison.OrdinalIgnoreCase))
        {
            AddScreenshot(screenshots, ScreenshotYear(folder) ?? item.TakenLocal.Year, item);
            return;
        }

        var target = onDrive
            .Where(e => string.Equals(e.Event.Folder, folder, StringComparison.OrdinalIgnoreCase))
            .MinBy(e => (item.TakenLocal - e.Start).Duration());
        if (target is null)
        {
            target = EventBuilder.ForFolder(folder);
            onDrive.Add(target);
        }
        target.Add([item], item.Meta.Location);
    }

    private static int? ScreenshotYear(string folder) =>
        int.TryParse(folder[ScreenshotPrefix.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var year)
            ? year
            : null;

    private static void AddScreenshot(Dictionary<int, List<MediaItem>> screenshots, int year, MediaItem item)
    {
        if (!screenshots.TryGetValue(year, out var list))
            screenshots[year] = list = [];
        list.Add(item);
    }

    private EventBuilder? NearestMatch(IEnumerable<EventBuilder> candidates, MediaUnit unit) =>
        NearestCovering(candidates.Where(e => e.IsWithin(unit.Location!.Value, options.DistanceGapKm)), unit.Time);

    private EventBuilder? NearestCovering(IEnumerable<EventBuilder> candidates, DateTime time) =>
        candidates.Where(e => e.Covers(time, options.TimeGap))
            .MinBy(e => (time - e.Start).Duration());

    private EventBuilder NextLocated(List<EventBuilder> located, MediaUnit unit)
    {
        var current = located.LastOrDefault();
        var continues = current is not null
            && unit.Time - current.End <= options.TimeGap
            && current.IsWithin(unit.Location!.Value, options.DistanceGapKm);
        return continues ? current! : StartNew(located);
    }

    private EventBuilder NextByTime(List<EventBuilder> unplaced, MediaUnit unit)
    {
        var current = unplaced.LastOrDefault();
        var continues = current is not null && unit.Time - current.End <= options.TimeGap;
        return continues ? current! : StartNew(unplaced);
    }

    private static EventBuilder StartNew(List<EventBuilder> events)
    {
        var created = EventBuilder.New();
        events.Add(created);
        return created;
    }
}
