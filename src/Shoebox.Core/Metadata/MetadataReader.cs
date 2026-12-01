using System.Globalization;
using System.Text.RegularExpressions;
using MetadataExtractor;
using MetadataExtractor.Formats.Exif;
using MetadataExtractor.Formats.Heif;
using MetadataExtractor.Formats.Jpeg;
using MetadataExtractor.Formats.Png;
using MetadataExtractor.Formats.QuickTime;
using MetadataExtractor.Formats.Xmp;
using Shoebox.Core.Model;
using Directory = MetadataExtractor.Directory;

namespace Shoebox.Core.Metadata;

public sealed partial class MetadataReader : IMetadataReader
{
    public MediaMetadata Read(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var dirs = ImageMetadataReader.ReadMetadata(stream);
            var metadata = FromDirectories(dirs);
            if (!dirs.Any(d => d.Name.StartsWith("QuickTime", StringComparison.Ordinal)))
                return metadata;

            return metadata with { QuickTimeWithOffset = QuickTimeCreationDate.Read(stream) ?? metadata.QuickTimeWithOffset };
        }
        catch
        {
            return MediaMetadata.Unreadable;
        }
    }

    public static MediaMetadata FromDirectories(IReadOnlyList<Directory> dirs)
    {
        var exifSub = dirs.OfType<ExifSubIfdDirectory>().FirstOrDefault();
        var exif0 = dirs.OfType<ExifIfd0Directory>().FirstOrDefault();
        var quickTimeMeta = dirs.OfType<QuickTimeMetadataHeaderDirectory>().FirstOrDefault();
        var movieHeader = dirs.OfType<QuickTimeMovieHeaderDirectory>().FirstOrDefault();

        DateTime? exifLocal = exifSub is not null && exifSub.TryGetDateTime(ExifDirectoryBase.TagDateTimeOriginal, out var taken)
            ? taken
            : null;

        return new MediaMetadata(
            exifLocal,
            ParseOffset(exifSub?.GetString(ExifDirectoryBase.TagTimeZoneOriginal)),
            ReadQuickTimeCreation(quickTimeMeta),
            ReadMovieCreated(movieHeader) ?? ReadCreationDateAsUtc(quickTimeMeta),
            ReadLocation(dirs, quickTimeMeta),
            exif0?.GetString(ExifDirectoryBase.TagMake)?.Trim() ?? quickTimeMeta?.GetString(QuickTimeMetadataHeaderDirectory.TagMake)?.Trim(),
            exif0?.GetString(ExifDirectoryBase.TagModel)?.Trim() ?? quickTimeMeta?.GetString(QuickTimeMetadataHeaderDirectory.TagModel)?.Trim(),
            HasScreenshotMarker(exifSub, dirs),
            ReadSize(dirs, exifSub, ExifDirectoryBase.TagExifImageWidth, PngDirectory.TagImageWidth, JpegDirectory.TagImageWidth, QuickTimeTrackHeaderDirectory.TagWidth, HeicImagePropertiesDirectory.TagImageWidth),
            ReadSize(dirs, exifSub, ExifDirectoryBase.TagExifImageHeight, PngDirectory.TagImageHeight, JpegDirectory.TagImageHeight, QuickTimeTrackHeaderDirectory.TagHeight, HeicImagePropertiesDirectory.TagImageHeight));
    }

    private static TimeSpan? ParseOffset(string? text)
    {
        if (text is null)
            return null;
        var match = OffsetPattern().Match(text.Trim());
        if (!match.Success)
            return null;
        var span = new TimeSpan(
            int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture),
            int.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture), 0);
        if (span > TimeSpan.FromHours(14))
            return null;
        return match.Groups[1].Value == "-" ? -span : span;
    }

    private static DateTimeOffset? ReadQuickTimeCreation(QuickTimeMetadataHeaderDirectory? dir)
    {
        var value = dir?.GetObject(QuickTimeMetadataHeaderDirectory.TagCreationDate);
        return value switch
        {
            DateTimeOffset offset => offset,
            string text => QuickTimeCreationDate.Parse(text),
            _ => null,
        };
    }

    private static DateTime? ReadCreationDateAsUtc(QuickTimeMetadataHeaderDirectory? dir) =>
        dir?.GetObject(QuickTimeMetadataHeaderDirectory.TagCreationDate) is DateTime moment
            ? DateTime.SpecifyKind(moment.ToUniversalTime(), DateTimeKind.Utc)
            : null;

    private static DateTime? ReadMovieCreated(QuickTimeMovieHeaderDirectory? dir)
    {
        if (dir is null || !dir.TryGetDateTime(QuickTimeMovieHeaderDirectory.TagCreated, out var created))
            return null;
        return created.Year < 1970 ? null : DateTime.SpecifyKind(created, DateTimeKind.Utc);
    }

    private static GeoPoint? ReadLocation(IReadOnlyList<Directory> dirs, QuickTimeMetadataHeaderDirectory? quickTimeMeta)
    {
        foreach (var gps in dirs.OfType<GpsDirectory>())
        {
            if (gps.TryGetGeoLocation(out var location))
                return new GeoPoint(location.Latitude, location.Longitude);
        }

        var iso = quickTimeMeta?.GetString(QuickTimeMetadataHeaderDirectory.TagGpsLocation);
        if (iso is null)
            return null;
        var match = Iso6709Pattern().Match(iso.Trim());
        return match.Success
            ? new GeoPoint(
                double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture),
                double.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture))
            : null;
    }

    private static bool HasScreenshotMarker(ExifSubIfdDirectory? exifSub, IReadOnlyList<Directory> dirs)
    {
        var comment = exifSub?.GetDescription(ExifDirectoryBase.TagUserComment);
        if (comment is not null && comment.Contains("Screenshot", StringComparison.OrdinalIgnoreCase))
            return true;

        return dirs.OfType<XmpDirectory>().Any(xmp =>
            xmp.XmpMeta?.Properties.Any(p => p.Value?.Contains("Screenshot", StringComparison.OrdinalIgnoreCase) == true) == true);
    }

    private static int? ReadSize(IReadOnlyList<Directory> dirs, ExifSubIfdDirectory? exifSub, int exifTag, int pngTag, int jpegTag, int trackTag, int heicTag)
    {
        return FromDirectory(exifSub, exifTag)
            ?? FromDirectory(dirs.OfType<PngDirectory>().FirstOrDefault(), pngTag)
            ?? FromDirectory(dirs.OfType<JpegDirectory>().FirstOrDefault(), jpegTag)
            ?? FromDirectory(dirs.OfType<HeicImagePropertiesDirectory>().FirstOrDefault(), heicTag)
            ?? dirs.OfType<QuickTimeTrackHeaderDirectory>().Select(d => FromDirectory(d, trackTag)).FirstOrDefault(v => v is > 0);
    }

    private static int? FromDirectory(Directory? dir, int tag)
    {
        if (dir is null || !dir.TryGetDouble(tag, out var value) || value <= 0)
            return null;
        return (int)value;
    }

    [GeneratedRegex(@"^([+-])([0-9]{2}):([0-5][0-9])$")]
    private static partial Regex OffsetPattern();

    [GeneratedRegex(@"^([+-][0-9]+(?:\.[0-9]+)?)([+-][0-9]+(?:\.[0-9]+)?)")]
    private static partial Regex Iso6709Pattern();
}
