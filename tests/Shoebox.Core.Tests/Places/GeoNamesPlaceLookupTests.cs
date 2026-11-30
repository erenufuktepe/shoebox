using Shoebox.Core.Model;
using Shoebox.Core.Places;

namespace Shoebox.Core.Tests.Places;

public class GeoNamesPlaceLookupTests
{
    private static readonly PlaceRow[] Missouri =
    [
        new("Columbia", "Missouri", "United States", 38.9517, -92.3341),
        new("Jefferson City", "Missouri", "United States", 38.5767, -92.1735),
    ];

    [Fact]
    public void Nearest_WithinRadius_ReturnsCity()
    {
        var lookup = new GeoNamesPlaceLookup(Missouri, 30);

        var place = lookup.Find(new GeoPoint(38.9000, -92.3300));

        Assert.Equal("Columbia", place?.City);
    }

    [Fact]
    public void BeyondRadius_WithinRegion_ReturnsAdmin1()
    {
        var lookup = new GeoNamesPlaceLookup(Missouri, 30);

        var place = lookup.Find(new GeoPoint(38.9517 + 60.0 / 111.19, -92.3341));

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
        var lookup = new GeoNamesPlaceLookup([new("Taveuni", "Northern", "Fiji", -16.9, 179.9)], 30);

        var place = lookup.Find(new GeoPoint(-16.9, -179.95));

        Assert.Equal("Taveuni", place?.City);
    }

    [Fact]
    public void HighLatitude_ScansEnoughLongitudeCells()
    {
        var lookup = new GeoNamesPlaceLookup([new("Tromso", "Troms", "Norway", 69.65, 18.0)], 30);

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
}
