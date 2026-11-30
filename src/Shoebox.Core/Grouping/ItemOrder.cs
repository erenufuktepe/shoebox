using Shoebox.Core.Model;

namespace Shoebox.Core.Grouping;

internal sealed class ItemOrder : IComparer<MediaItem?>
{
    public static ItemOrder Instance { get; } = new();

    public int Compare(MediaItem? x, MediaItem? y)
    {
        if (ReferenceEquals(x, y)) return 0;
        if (x is null) return -1;
        if (y is null) return 1;
        var byTime = x.TakenLocal.CompareTo(y.TakenLocal);
        return byTime != 0 ? byTime : string.CompareOrdinal(x.File.Path, y.File.Path);
    }
}
