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
        var onDrive = existing
            .OrderBy(e => e.Start)
            .ThenBy(e => e.Folder, StringComparer.Ordinal)
            .ThenBy(e => e.Id)
            .Select(EventBuilder.FromExisting)
            .ToList();
        var screenshots = new Dictionary<int, List<MediaItem>>();
        var loose = new List<MediaUnit>();

        foreach (var unit in PairUnits.Build(items))
        {
            if (AssignedFolder(unit.Items, assignedFolders) is { } assignment)
            {
                PlaceAssigned(unit.Items, assignment.Folder, assignment.Anchor, onDrive, screenshots);
                continue;
            }
            var rest = new List<MediaItem>();
            foreach (var item in unit.Items)
            {
                if (item.IsScreenshot)
                    AddScreenshot(screenshots, item.TakenLocal.Year, item);
                else
                    rest.Add(item);
            }
            if (rest.Count == unit.Items.Count) loose.Add(unit);
            else if (rest.Count > 0) loose.Add(MediaUnit.From(rest));
        }

        var units = loose.OrderBy(u => u.Lead, ItemOrder.Instance).ToList();

        var located = new List<EventBuilder>();
        foreach (var unit in units.Where(u => u.Location is not null))
            (NearestMatch(onDrive, unit) ?? NextLocated(located, unit)).Join(unit);

        var placed = onDrive.Concat(located).ToList();
        var unplaced = new List<EventBuilder>();
        foreach (var unit in units.Where(u => u.Location is null))
            (NearestCovering(placed, unit.Time) ?? NextByTime(unplaced, unit)).Join(unit);

        var events = onDrive.Where(e => !e.IsEmpty)
            .Concat(located)
            .Concat(unplaced)
            .Select(e => e.Build())
            .OrderBy(e => e.Start)
            .ToList();

        foreach (var list in screenshots.Values)
            list.Sort(ItemOrder.Instance);

        return new GroupingResult(events, screenshots);
    }

    private static (string Folder, MediaItem Anchor)? AssignedFolder(
        IEnumerable<MediaItem> pair,
        IReadOnlyDictionary<string, string> assignedFolders) =>
        pair.Where(i => assignedFolders.ContainsKey(i.File.Path))
            .OrderBy(i => i.IsVideo)
            .Select(i => ((string, MediaItem)?)(assignedFolders[i.File.Path], i))
            .FirstOrDefault();

    private static void PlaceAssigned(
        IReadOnlyList<MediaItem> pair,
        string folder,
        MediaItem anchor,
        List<EventBuilder> onDrive,
        Dictionary<int, List<MediaItem>> screenshots)
    {
        if (folder.StartsWith(ScreenshotPrefix, StringComparison.OrdinalIgnoreCase))
        {
            var year = ScreenshotYear(folder) ?? anchor.TakenLocal.Year;
            foreach (var item in pair)
                AddScreenshot(screenshots, year, item);
            return;
        }

        var target = onDrive
            .Where(e => string.Equals(e.Event.Folder, folder, StringComparison.OrdinalIgnoreCase))
            .MinBy(e => (anchor.TakenLocal - e.Start).Duration());
        if (target is null)
        {
            target = EventBuilder.ForFolder(folder);
            onDrive.Add(target);
        }
        target.Assign(pair);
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
            && unit.Time - current.MatchEnd <= options.TimeGap
            && current.IsWithin(unit.Location!.Value, options.DistanceGapKm);
        return continues ? current! : StartNew(located);
    }

    private EventBuilder NextByTime(List<EventBuilder> unplaced, MediaUnit unit)
    {
        var current = unplaced.LastOrDefault();
        var continues = current is not null && unit.Time - current.MatchEnd <= options.TimeGap;
        return continues ? current! : StartNew(unplaced);
    }

    private static EventBuilder StartNew(List<EventBuilder> events)
    {
        var created = EventBuilder.New();
        events.Add(created);
        return created;
    }
}
