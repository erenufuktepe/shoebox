namespace Shoebox.Core.Model;

public sealed record MediaItem(
    SourceFile File,
    MediaMetadata Meta,
    DateTime TakenLocal,
    TimeSpan? Offset,
    bool DateGuessed,
    bool IsVideo,
    bool IsScreenshot,
    Place? Place,
    string PairKey);
