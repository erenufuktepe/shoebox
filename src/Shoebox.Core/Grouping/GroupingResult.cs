using Shoebox.Core.Model;

namespace Shoebox.Core.Grouping;

public sealed record GroupingResult(
    IReadOnlyList<PhotoEvent> Events,
    IReadOnlyDictionary<int, List<MediaItem>> ScreenshotsByYear);
