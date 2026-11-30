using Shoebox.Core.Model;

namespace Shoebox.Core.Grouping;

internal sealed record MediaUnit(IReadOnlyList<MediaItem> Items, MediaItem Lead)
{
    public DateTime Time => Lead.TakenLocal;

    public GeoPoint? Location => Lead.Meta.Location;

    public static IReadOnlyList<MediaUnit> Build(IEnumerable<MediaItem> items) =>
        items.GroupBy(i => i.PairKey, StringComparer.Ordinal)
            .Select(g => new MediaUnit(g.ToList(), LeadOf(g)))
            .OrderBy(u => u.Time)
            .ToList();

    private static MediaItem LeadOf(IEnumerable<MediaItem> items)
    {
        var byTime = items.OrderBy(i => i.TakenLocal).ToList();
        return byTime.FirstOrDefault(i => !i.IsVideo) ?? byTime[0];
    }
}
