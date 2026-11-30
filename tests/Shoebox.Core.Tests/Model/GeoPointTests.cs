using Shoebox.Core.Model;

namespace Shoebox.Core.Tests.Model;

public class GeoPointTests
{
    [Fact]
    public void Distance_IstanbulToAnkara_IsAbout350Km()
    {
        var distance = new GeoPoint(41.0082, 28.9784).DistanceKm(new GeoPoint(39.9334, 32.8597));

        Assert.InRange(distance, 345, 355);
    }

    [Fact]
    public void Distance_SamePoint_IsZero()
    {
        var point = new GeoPoint(41.0082, 28.9784);

        Assert.Equal(0, point.DistanceKm(point), 6);
    }
}
