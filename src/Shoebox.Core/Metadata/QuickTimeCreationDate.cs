using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Shoebox.Core.Metadata;

internal static partial class QuickTimeCreationDate
{
    private const long MaxMoovBytes = 64L * 1024 * 1024;
    private static readonly TimeSpan MaxOffset = TimeSpan.FromHours(14);

    public static DateTimeOffset? Read(Stream stream)
    {
        try
        {
            var moov = ReadMoov(stream);
            return moov is null ? null : Parse(Encoding.Latin1.GetString(moov));
        }
        catch (Exception e) when (e is IOException or NotSupportedException or ArgumentException)
        {
            return null;
        }
    }

    private static byte[]? ReadMoov(Stream stream)
    {
        Span<byte> header = stackalloc byte[16];
        long position = 0;
        var length = stream.Length;

        while (position + 8 <= length)
        {
            stream.Position = position;
            stream.ReadExactly(header[..8]);
            long size = BinaryPrimitives.ReadUInt32BigEndian(header);
            var isMoov = header.Slice(4, 4).SequenceEqual("moov"u8);
            var headerSize = 8;

            if (size == 1)
            {
                if (position + 16 > length)
                    return null;
                stream.ReadExactly(header.Slice(8, 8));
                size = (long)BinaryPrimitives.ReadUInt64BigEndian(header[8..]);
                headerSize = 16;
            }
            else if (size == 0)
            {
                size = length - position;
            }

            if (size < headerSize || position + size > length)
                return null;

            if (isMoov)
            {
                var payload = size - headerSize;
                if (payload > MaxMoovBytes)
                    return null;
                var buffer = new byte[payload];
                stream.ReadExactly(buffer);
                return buffer;
            }

            position += size;
        }

        return null;
    }

    public static DateTimeOffset? Parse(string text)
    {
        foreach (Match match in StampPattern().Matches(text))
        {
            if (!DateTime.TryParseExact(match.Groups[1].Value, "yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var local))
                continue;

            var hours = int.Parse(match.Groups[3].Value.AsSpan(1), CultureInfo.InvariantCulture);
            var minutes = int.Parse(match.Groups[4].Value, CultureInfo.InvariantCulture);
            var span = new TimeSpan(hours, minutes, 0);
            if (minutes > 59 || span > MaxOffset)
                continue;

            return new DateTimeOffset(local, match.Groups[3].Value[0] == '-' ? -span : span);
        }

        return null;
    }

    [GeneratedRegex(@"([0-9]{4}-[0-9]{2}-[0-9]{2}T[0-9]{2}:[0-9]{2}:[0-9]{2})(([+-][0-9]{2}):?([0-9]{2}))")]
    private static partial Regex StampPattern();
}
