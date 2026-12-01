using Shoebox.Core.Model;

namespace Shoebox.Core.Grouping;

internal sealed record MediaUnit(IReadOnlyList<MediaItem> Items, MediaItem Lead)
{
    public DateTime Time => Lead.TakenLocal;

    public GeoPoint? Location => Lead.Meta.Location;

    public static MediaUnit From(IReadOnlyList<MediaItem> pair)
    {
        var ordered = pair.Order(ItemOrder.Instance).ToList();
        return new MediaUnit(ordered, ordered.FirstOrDefault(i => !i.IsVideo) ?? ordered[0]);
    }
}
