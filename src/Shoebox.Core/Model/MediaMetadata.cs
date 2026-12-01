namespace Shoebox.Core.Model;

public sealed record MediaMetadata(
    DateTime? ExifLocal,
    TimeSpan? ExifOffset,
    DateTimeOffset? QuickTimeWithOffset,
    DateTime? QuickTimeUtc,
    GeoPoint? Location,
    string? Make,
    string? Model,
    bool ScreenshotTag,
    int? Width,
    int? Height)
{
    public static MediaMetadata Empty { get; } =
        new(null, null, null, null, null, null, null, false, null, null);

    public static MediaMetadata Unreadable { get; } = Empty with { ReadFailed = true };

    public bool ReadFailed { get; init; }
}
