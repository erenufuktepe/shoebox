using Shoebox.Core.Model;
using Shoebox.Core.Places;

namespace Shoebox.Core.Tests.Places;

public class GeoNamesPlaceLookupTests
{
    private const double KmPerDegreeLat = 111.19;

    private static readonly PlaceRow[] Missouri =
    [
        new("Columbia", "Missouri", "United States", 38.9517, -92.3341, 126_254),
        new("Jefferson City", "Missouri", "United States", 38.5767, -92.1735, 43_228),
    ];

    private static GeoPoint North(GeoPoint from, double km) => new(from.Lat + km / KmPerDegreeLat, from.Lon);

    [Fact]
    public void Nearest_WithinRadius_ReturnsCity()
    {
        var lookup = new GeoNamesPlaceLookup(Missouri, 30);

        var place = lookup.Find(new GeoPoint(38.9000, -92.3300));

        Assert.Equal("Columbia", place?.City);
    }

    [Fact]
    public void BiggerPlaceWithin15Km_WinsOverNearerNeighbourhood()
    {
        var point = new GeoPoint(10, 10);
        var lookup = new GeoNamesPlaceLookup(
        [
            new("Old Quarter", "Region", "Country", North(point, 1).Lat, 10, 200_000),
            new("Big City", "Region", "Country", North(point, 12).Lat, 10, 5_000_000),
        ], 30);

        Assert.Equal("Big City", lookup.Find(point)?.City);
    }

    [Fact]
    public void BiggerPlaceBeyond15Km_KeepsTheNearTown()
    {
        var point = new GeoPoint(10, 10);
        var lookup = new GeoNamesPlaceLookup(
        [
            new("Small Town", "Region", "Country", North(point, 3).Lat, 10, 2_000),
            new("Big City", "Region", "Country", North(point, 20).Lat, 10, 5_000_000),
        ], 30);

        Assert.Equal("Small Town", lookup.Find(point)?.City);
    }

    [Fact]
    public void NothingWithin15Km_NearestWithinRadius()
    {
        var point = new GeoPoint(10, 10);
        var lookup = new GeoNamesPlaceLookup(
        [
            new("Near Village", "Region", "Country", North(point, 18).Lat, 10, 1_000),
            new("Far City", "Region", "Country", North(point, 28).Lat, 10, 5_000_000),
        ], 30);

        Assert.Equal("Near Village", lookup.Find(point)?.City);
    }

    [Fact]
    public void BeyondRadius_WithinRegion_ReturnsAdmin1()
    {
        var lookup = new GeoNamesPlaceLookup(Missouri, 30);

        var place = lookup.Find(new GeoPoint(38.9517 + 60.0 / KmPerDegreeLat, -92.3341));

        Assert.Equal("Missouri, United States", place?.Label);
    }

    [Fact]
    public void FarAway_ReturnsNull()
    {
        var lookup = new GeoNamesPlaceLookup(Missouri, 30);

        Assert.Null(lookup.Find(new GeoPoint(0, -140)));
    }

    [Fact]
    public void AntimeridianWrap()
    {
        var lookup = new GeoNamesPlaceLookup([new("Taveuni", "Northern", "Fiji", -16.9, 179.9, 9_000)], 30);

        var place = lookup.Find(new GeoPoint(-16.9, -179.95));

        Assert.Equal("Taveuni", place?.City);
    }

    [Fact]
    public void HighLatitude_ScansEnoughLongitudeCells()
    {
        var lookup = new GeoNamesPlaceLookup([new("Tromso", "Troms", "Norway", 69.65, 18.0, 64_000)], 30);

        var place = lookup.Find(new GeoPoint(69.65, 18.0 + 0.7));

        Assert.Equal("Tromso", place?.City);
    }

    [Fact]
    public void Embedded_Istanbul()
    {
        var lookup = GeoNamesPlaceLookup.LoadEmbedded(30);

        Assert.Equal("Türkiye", lookup.Find(new GeoPoint(41.0082, 28.9784))?.Country);
        Assert.Equal("Indonesia", lookup.Find(new GeoPoint(-8.6705, 115.2126))?.Country);
    }

    [Fact]
    public void Embedded_IstanbulNeighbourhood_IsIstanbul()
    {
        var lookup = GeoNamesPlaceLookup.LoadEmbedded(30);

        Assert.Equal("Istanbul", lookup.Find(new GeoPoint(41.03, 28.98))?.City);
    }
}
