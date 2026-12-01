using Shoebox.Core.Grouping;
using Shoebox.Core.Tests.TestSupport;

namespace Shoebox.Core.Tests.Grouping;

public class PairUnitsTests
{
    private static readonly DateTime T = new(2021, 8, 14, 10, 0, 0);

    [Fact]
    public void SameNameYearsApart_AreSeparateUnits()
    {
        var old = Items.Photo("IMG_1234.JPG", new DateTime(2015, 3, 1, 9, 0, 0));
        var recent = Items.Photo("IMG_1234.HEIC", T);

        var units = PairUnits.Build([recent, old]);

        Assert.Equal(2, units.Count);
        Assert.Equal([old], units[0].Items);
        Assert.Equal([recent], units[1].Items);
    }

    [Fact]
    public void LivePhotoHalvesSecondsApart_AreOneUnit_LedByTheStill()
    {
        var motion = Items.Video("IMG_1234.MOV", T);
        var still = Items.Photo("IMG_1234.HEIC", T.AddSeconds(2));

        var unit = Assert.Single(PairUnits.Build([motion, still]));

        Assert.Equal(still, unit.Lead);
        Assert.Equal([motion, still], unit.Items);
    }

    [Fact]
    public void EditedCopy_WithSameTakenTime_JoinsTheOriginal()
    {
        var original = Items.Photo("IMG_1234.HEIC", T);
        var edited = Items.Photo("IMG_E1234.HEIC", T);
        var motion = Items.Video("IMG_1234.MOV", T.AddSeconds(1));

        var unit = Assert.Single(PairUnits.Build([edited, motion, original]));

        Assert.Equal(3, unit.Items.Count);
    }

    [Fact]
    public void TwoMinuteWindow_IsInclusive_AndMeasuredFromTheLead()
    {
        var still = Items.Photo("IMG_1234.HEIC", T);
        var inside = Items.Video("IMG_1234.MOV", T.AddMinutes(2));
        var outside = Items.Video("IMG_1234.mp4", T.AddMinutes(2).AddSeconds(1));

        var units = PairUnits.Build([still, inside, outside]);

        Assert.Equal(2, units.Count);
        Assert.Equal([still, inside], units[0].Items);
        Assert.Equal([outside], units[1].Items);
    }

    [Fact]
    public void LaterPairWithSameName_FormsItsOwnUnit()
    {
        var old = Items.Photo("IMG_1234.JPG", new DateTime(2015, 3, 1, 9, 0, 0));
        var still = Items.Photo("IMG_1234.HEIC", T);
        var motion = Items.Video("IMG_1234.MOV", T.AddSeconds(1));

        var units = PairUnits.Build([motion, old, still]);

        Assert.Equal([[old], [still, motion]], units.Select(u => u.Items.ToList()));
    }
}
