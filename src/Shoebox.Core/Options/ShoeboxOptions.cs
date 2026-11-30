namespace Shoebox.Core.Options;

public sealed record ShoeboxOptions(
    long CapBytes = 200L * 1024 * 1024 * 1024,
    TimeSpan TimeGap = default,
    double DistanceGapKm = 50,
    double PlaceRadiusKm = 30,
    int ParallelCopies = 2,
    int BufferBytes = 1024 * 1024)
{
    public static ShoeboxOptions Default { get; } = new();

    public TimeSpan TimeGap { get; init; } = TimeGap == default ? TimeSpan.FromHours(6) : TimeGap;
}
