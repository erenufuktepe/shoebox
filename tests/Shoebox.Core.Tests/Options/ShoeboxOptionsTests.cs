using Shoebox.Core.Options;

namespace Shoebox.Core.Tests.Options;

public class ShoeboxOptionsTests
{
    [Fact]
    public void Default_MatchesGlobalConstraints()
    {
        var o = ShoeboxOptions.Default;

        Assert.Equal(200L * 1024 * 1024 * 1024, o.CapBytes);
        Assert.Equal(TimeSpan.FromHours(6), o.TimeGap);
        Assert.Equal(50, o.DistanceGapKm);
        Assert.Equal(30, o.PlaceRadiusKm);
        Assert.Equal(2, o.ParallelCopies);
        Assert.Equal(1024 * 1024, o.BufferBytes);
    }
}
