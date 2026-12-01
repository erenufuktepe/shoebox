using System.Globalization;
using System.IO.Compression;
using System.Reflection;
using Shoebox.Core.Model;

namespace Shoebox.Core.Places;

public sealed record PlaceRow(string Name, string? Admin1, string Country, double Lat, double Lon, long Population);

public sealed class GeoNamesPlaceLookup : IPlaceLookup
{
    private const double CellDegrees = 0.5;
    private const double NearbyKm = 15;
    private const double KmPerDegreeLat = 111.32;
    private const string ResourceName = "Shoebox.Core.Places.Resources.places.tsv.gz";

    private readonly Dictionary<(int Lat, int Lon), List<PlaceRow>> _grid = [];
    private readonly double _radiusKm;
    private readonly double _regionRadiusKm;

    public GeoNamesPlaceLookup(IEnumerable<PlaceRow> rows, double radiusKm, double regionRadiusKm = 200)
    {
        _radiusKm = radiusKm;
        _regionRadiusKm = Math.Max(regionRadiusKm, radiusKm);
        foreach (var row in rows)
        {
            var key = (CellOf(row.Lat), CellOf(row.Lon));
            if (!_grid.TryGetValue(key, out var cell))
                _grid[key] = cell = [];
            cell.Add(row);
        }
    }

    public static GeoNamesPlaceLookup LoadEmbedded(double radiusKm)
    {
        using var resource = typeof(GeoNamesPlaceLookup).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"Missing embedded resource {ResourceName}");
        using var gzip = new GZipStream(resource, CompressionMode.Decompress);
        using var reader = new StreamReader(gzip, new System.Text.UTF8Encoding(false));
        return new GeoNamesPlaceLookup(ReadRows(reader), radiusKm);
    }

    public Place? Find(GeoPoint p)
    {
        var (nearest, distanceKm, biggestNearby) = Search(p);
        if (nearest is null)
            return null;
        if (biggestNearby is not null)
            return new Place(biggestNearby.Name, biggestNearby.Admin1, biggestNearby.Country);
        if (distanceKm <= _radiusKm)
            return new Place(nearest.Name, nearest.Admin1, nearest.Country);
        if (distanceKm <= _regionRadiusKm)
            return new Place(nearest.Admin1 ?? nearest.Country, nearest.Admin1, nearest.Country);
        return null;
    }

    private (PlaceRow? Nearest, double DistanceKm, PlaceRow? BiggestNearby) Search(GeoPoint p)
    {
        var latSpan = (int)Math.Ceiling(_regionRadiusKm / KmPerDegreeLat / CellDegrees);
        var centerLat = CellOf(p.Lat);
        var centerLon = CellOf(p.Lon);
        var lonCells = 360 / CellDegrees;

        var kmPerLonDegree = KmPerDegreeLat * Math.Cos(Math.Min(Math.Abs(p.Lat) + _regionRadiusKm / KmPerDegreeLat, 89.0) * Math.PI / 180);
        var lonSpan = (int)Math.Ceiling(_regionRadiusKm / kmPerLonDegree / CellDegrees);
        lonSpan = (int)Math.Min(lonSpan, lonCells / 2);

        PlaceRow? best = null;
        var bestKm = double.MaxValue;
        PlaceRow? biggest = null;
        var nearbyKm = Math.Min(NearbyKm, _radiusKm);
        var minLatCell = Math.Max(centerLat - latSpan, CellOf(-90));
        var maxLatCell = Math.Min(centerLat + latSpan, CellOf(90));
        for (var latCell = minLatCell; latCell <= maxLatCell; latCell++)
        {
            for (var offset = -lonSpan; offset <= lonSpan; offset++)
            {
                var lonCell = WrapLonCell(centerLon + offset, (int)lonCells);
                if (!_grid.TryGetValue((latCell, lonCell), out var cell))
                    continue;
                foreach (var row in cell)
                {
                    var km = p.DistanceKm(new GeoPoint(row.Lat, row.Lon));
                    if (km < bestKm)
                    {
                        best = row;
                        bestKm = km;
                    }
                    if (km <= nearbyKm && (biggest is null || row.Population > biggest.Population))
                        biggest = row;
                }
            }
        }
        return (best, bestKm, biggest);
    }

    private static int CellOf(double degrees) => (int)Math.Floor(degrees / CellDegrees);

    private static int WrapLonCell(int cell, int lonCells)
    {
        var origin = CellOf(-180);
        return ((cell - origin) % lonCells + lonCells) % lonCells + origin;
    }

    private static IEnumerable<PlaceRow> ReadRows(StreamReader reader)
    {
        while (reader.ReadLine() is { } line)
        {
            var f = line.Split('\t');
            if (f.Length < 5)
                continue;
            yield return new PlaceRow(
                f[0],
                f[1].Length == 0 ? null : f[1],
                f[2],
                double.Parse(f[3], CultureInfo.InvariantCulture),
                double.Parse(f[4], CultureInfo.InvariantCulture),
                f.Length > 5 && long.TryParse(f[5], NumberStyles.None, CultureInfo.InvariantCulture, out var population)
                    ? population
                    : 0);
        }
    }
}
