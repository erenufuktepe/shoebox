using System.Buffers.Binary;
using System.Text;
using Shoebox.Core.Metadata;

namespace Shoebox.Core.Tests.Metadata;

public class QuickTimeCreationDateTests
{
    private static byte[] Box(string type, byte[] payload)
    {
        var bytes = new byte[8 + payload.Length];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, (uint)bytes.Length);
        Encoding.ASCII.GetBytes(type).CopyTo(bytes, 4);
        payload.CopyTo(bytes, 8);
        return bytes;
    }

    private static byte[] Ftyp() => Box("ftyp", Encoding.ASCII.GetBytes("qt  \0\0\0\0qt  "));

    private static byte[] Moov(string stamp) =>
        Box("moov", [.. new byte[12], .. Encoding.ASCII.GetBytes(stamp), .. new byte[7]]);

    private static DateTimeOffset? Parse(params byte[][] boxes)
    {
        using var stream = new MemoryStream(boxes.SelectMany(b => b).ToArray());
        return QuickTimeCreationDate.Read(stream);
    }

    [Fact]
    public void Offset_WithoutColon()
    {
        var result = Parse(Ftyp(), Moov("2023-08-21T14:31:52+0800"));

        Assert.Equal(new DateTimeOffset(2023, 8, 21, 14, 31, 52, TimeSpan.FromHours(8)), result);
        Assert.Equal(new DateTime(2023, 8, 21, 14, 31, 52), result!.Value.DateTime);
    }

    [Fact]
    public void Offset_WithColon()
    {
        var result = Parse(Ftyp(), Moov("2023-08-21T14:31:52-05:30"));

        Assert.Equal(new DateTimeOffset(2023, 8, 21, 14, 31, 52, -new TimeSpan(5, 30, 0)), result);
    }

    [Fact]
    public void MoovAfterLargeMdat_IsFound()
    {
        var result = Parse(Ftyp(), Box("mdat", new byte[8192]), Moov("2023-08-21T14:31:52+0800"));

        Assert.Equal(TimeSpan.FromHours(8), result!.Value.Offset);
    }

    [Fact]
    public void ImpossibleStamp_ReturnsNull()
    {
        Assert.Null(Parse(Ftyp(), Moov("2023-13-45T99:99:99+0800")));
    }

    [Fact]
    public void ImpossibleStampThenValid_UsesValid()
    {
        var result = Parse(Ftyp(), Moov("2023-13-45T99:99:99+0800 2023-08-21T14:31:52+0800"));

        Assert.Equal(new DateTime(2023, 8, 21, 14, 31, 52), result!.Value.DateTime);
    }

    [Fact]
    public void NoMoov_ReturnsNull()
    {
        Assert.Null(Parse(Ftyp(), Box("mdat", new byte[64])));
    }

    [Fact]
    public void TruncatedBox_ReturnsNull()
    {
        var moov = Moov("2023-08-21T14:31:52+0800");
        using var stream = new MemoryStream([.. Ftyp(), .. moov.Take(moov.Length - 10)]);

        Assert.Null(QuickTimeCreationDate.Read(stream));
    }

    [Fact]
    public void BoxSizeSmallerThanHeader_ReturnsNull()
    {
        var bad = new byte[8];
        BinaryPrimitives.WriteUInt32BigEndian(bad, 4);
        Encoding.ASCII.GetBytes("free").CopyTo(bad, 4);

        Assert.Null(Parse(Ftyp(), bad));
    }

    [Theory]
    [InlineData("2024-03-08T17:27:53+1430")]
    [InlineData("2024-03-08T17:27:53-14:01")]
    public void Offset_Beyond14Hours_IsIgnored(string stamp)
    {
        Assert.Null(QuickTimeCreationDate.Parse(stamp));
    }

    [Fact]
    public void Offset_Exactly14Hours_IsKept()
    {
        Assert.Equal(TimeSpan.FromHours(14), QuickTimeCreationDate.Parse("2024-03-08T17:27:53+1400")?.Offset);
    }

    [Fact]
    public void NonAsciiDigits_AreIgnored()
    {
        Assert.Null(QuickTimeCreationDate.Parse("2024-03-08T17:27:53+\u0660\u0666\u0660\u0660"));
    }
}
