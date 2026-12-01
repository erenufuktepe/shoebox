using Shoebox.Core.Model;

namespace Shoebox.Core.Grouping;

internal static class PairUnits
{
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(2);

    // Items share a PairKey by file name alone; iPhone reuses IMG_#### numbers, so only items taken
    // within the window of the unit's lead still are treated as one Live Photo / edit set.
    public static IReadOnlyList<MediaUnit> Build(IEnumerable<MediaItem> items)
    {
        var units = new List<MediaUnit>();
        foreach (var group in items.GroupBy(i => i.PairKey, StringComparer.Ordinal))
        {
            var remaining = group.Order(ItemOrder.Instance).ToList();
            while (remaining.Count > 0)
            {
                var lead = remaining.FirstOrDefault(i => !i.IsVideo) ?? remaining[0];
                var members = remaining.Where(i => (i.TakenLocal - lead.TakenLocal).Duration() <= Window).ToList();
                remaining.RemoveAll(i => members.Contains(i));
                units.Add(new MediaUnit(members, lead));
            }
        }
        return units.OrderBy(u => u.Lead, ItemOrder.Instance).ToList();
    }
}
