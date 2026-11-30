using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Shoebox.Core.Metadata;

internal static partial class QuickTimeCreationDate
{
    private const long MaxMoovBytes = 64L * 1024 * 1024;

    public static DateTimeOffset? Read(Stream stream)
    {
        try
        {
            var moov = ReadMoov(stream);
            return moov is null ? null : Search(moov);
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

    private static DateTimeOffset? Search(byte[] moov)
    {
        var match = StampPattern().Match(Encoding.Latin1.GetString(moov));
        if (!match.Success)
            return null;

        var local = DateTime.ParseExact(match.Groups[1].Value, "yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture);
        var span = new TimeSpan(int.Parse(match.Groups[3].Value.AsSpan(1), CultureInfo.InvariantCulture), int.Parse(match.Groups[4].Value, CultureInfo.InvariantCulture), 0);
        return new DateTimeOffset(local, match.Groups[3].Value[0] == '-' ? -span : span);
    }

    [GeneratedRegex(@"(\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2})(([+-]\d{2}):?(\d{2}))")]
    private static partial Regex StampPattern();
}
