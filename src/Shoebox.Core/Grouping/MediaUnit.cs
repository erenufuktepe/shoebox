using Shoebox.Core.Model;

namespace Shoebox.Core.Grouping;

internal sealed record MediaUnit(IReadOnlyList<MediaItem> Items, MediaItem Lead)
{
    public DateTime Time => Lead.TakenLocal;

    public GeoPoint? Location => Lead.Meta.Location;

    public static IReadOnlyList<MediaUnit> Build(IEnumerable<MediaItem> items) =>
        items.GroupBy(i => i.PairKey, StringComparer.Ordinal)
            .Select(g => From(g.ToList()))
            .OrderBy(u => u.Lead, ItemOrder.Instance)
            .ToList();

    public static MediaUnit From(IReadOnlyList<MediaItem> pair)
    {
        var ordered = pair.Order(ItemOrder.Instance).ToList();
        return new MediaUnit(ordered, ordered.FirstOrDefault(i => !i.IsVideo) ?? ordered[0]);
    }
}
