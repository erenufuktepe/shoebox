using System.Globalization;
using System.Text.RegularExpressions;
using Shoebox.Core.Model;

namespace Shoebox.Core.Metadata;

public sealed record ResolvedDate(DateTime Local, TimeSpan? Offset, DateSource Source)
{
    public bool Guessed => Source is DateSource.FileName or DateSource.FileCreated;
}

public sealed partial class DateResolver(TimeProvider clock, TimeZoneInfo pcZone)
{
    private static readonly DateTime Earliest = new(2000, 1, 1);

    [GeneratedRegex(@"(20[0-9]{2})([0-9]{2})([0-9]{2})[_-]?([0-9]{2})([0-9]{2})([0-9]{2})")]
    private static partial Regex FileNamePattern();

    public ResolvedDate Resolve(SourceFile f, MediaMetadata m)
    {
        foreach (var candidate in Candidates(f, m))
        {
            if (IsPlausible(candidate.Local))
                return candidate;
        }

        return new ResolvedDate(f.CreationTimeLocal, null, DateSource.FileCreated);
    }

    public IReadOnlyList<ResolvedDate> FixUtcOnly(IReadOnlyList<(ResolvedDate Date, GeoPoint? Location)> items)
    {
        var anchors = items
            .Where(i => i.Date.Offset is not null)
            .Select(i => (Instant: i.Date.Local - i.Date.Offset!.Value, Offset: i.Date.Offset!.Value))
            .ToList();

        return items.Select(i => NeedsFix(i) ? Fix(i.Date, anchors) : i.Date).ToList();
    }

    private static bool NeedsFix((ResolvedDate Date, GeoPoint? Location) item) =>
        item.Date.Source == DateSource.QuickTimeUtc && item.Location is not null;

    private ResolvedDate Fix(ResolvedDate date, List<(DateTime Instant, TimeSpan Offset)> anchors)
    {
        if (anchors.Count == 0)
            return date;

        var instant = TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(date.Local, DateTimeKind.Unspecified), pcZone);
        var nearest = anchors.MinBy(a => (a.Instant - instant).Duration());
        return date with { Local = instant + nearest.Offset, Offset = nearest.Offset };
    }

    private IEnumerable<ResolvedDate> Candidates(SourceFile f, MediaMetadata m)
    {
        if (m.ExifLocal is { } exif)
        {
            yield return m.ExifOffset is { } offset
                ? new ResolvedDate(exif, offset, DateSource.ExifWithOffset)
                : new ResolvedDate(exif, null, DateSource.ExifLocal);
        }

        if (m.QuickTimeWithOffset is { } qt)
            yield return new ResolvedDate(qt.DateTime, qt.Offset, DateSource.QuickTimeWithOffset);

        if (m.QuickTimeUtc is { } utc)
        {
            var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), pcZone);
            yield return new ResolvedDate(local, null, DateSource.QuickTimeUtc);
        }

        if (FromFileName(f.Path) is { } named)
            yield return new ResolvedDate(named, null, DateSource.FileName);
    }

    private static DateTime? FromFileName(string path)
    {
        var match = FileNamePattern().Match(Path.GetFileNameWithoutExtension(path));
        if (!match.Success)
            return null;

        var g = match.Groups;
        try
        {
            return new DateTime(Part(g, 1), Part(g, 2), Part(g, 3), Part(g, 4), Part(g, 5), Part(g, 6));
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
    }

    private static int Part(GroupCollection g, int i) => int.Parse(g[i].Value, CultureInfo.InvariantCulture);

    private bool IsPlausible(DateTime local)
    {
        var latest = TimeZoneInfo.ConvertTime(clock.GetUtcNow(), pcZone).DateTime.AddDays(1);
        return local >= Earliest && local <= latest;
    }
}
