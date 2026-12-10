using System.Text.Json;
using Bastion.Modules.Housing.Application.Abstractions;
using Bastion.Modules.Housing.Domain;

namespace Bastion.Modules.Housing.Infrastructure.Osm;

// Our categories in OpenStreetMap's tags, and a line of `osmium export -f geojsonseq` read as a point of interest.
// Rules checked on the extract of Poland (2026-12-09): `leisure=swimming_pool` is mostly garden pools; parcel lockers are
// only InPost's (Paczkomat, Appkomat); industry is `man_made=works` (`landuse=industrial` is mostly warehouses).
public static class OsmPointsOfInterest
{
    // For `osmium tags-filter`: every object a category may come from; ReadCategory decides which ones are.
    public static readonly IReadOnlyList<string> FilterExpressions =
    [
        "nwr/shop=supermarket",
        "nwr/amenity=parcel_locker,pharmacy,cinema,bar,pub,restaurant,clinic,doctors,hospital,parking",
        "nwr/healthcare=clinic,hospital",
        "n/highway=bus_stop",
        "n/railway=tram_stop",
        "nwr/railway=station,halt",
        "nwr/station=subway",
        "nwr/leisure=fitness_centre,swimming_pool,water_park,sports_centre",
        "wr/leisure=park",
        "wr/landuse=forest",
        "wr/natural=wood",
        "wr/man_made=works",
    ];

    private const double EarthRadiusM = 6_371_000;
    private const double MetresPerDegree = Math.PI / 180 * EarthRadiusM;
    private const double SquareMetresPerHectare = 10_000;

    private static readonly HashSet<string> ClosedAccess = ["private", "customers", "no", "permit", "delivery"];

    // Where a parcel locker's company is written.
    private static readonly string[] OperatorKeys = ["brand", "operator", "name"];

    // Null when the object is none of ours (osmium also exports the tagged nodes of outlines, e.g. a gate on a forest's
    // edge) or a forest smaller than minForestHectares. A line without a usable geometry throws FormatException.
    // The geometry goes on as osmium wrote it (GeoJSON); the database measures it.
    public static ParsedPointOfInterest? Read(string line, double minForestHectares)
    {
        using var document = JsonDocument.Parse(line.TrimStart('\x1e'));
        var feature = document.RootElement;
        var properties = feature.GetProperty("properties");
        if (ReadCategory(properties) is not { } category)
        {
            return null;
        }

        var geometry = feature.GetProperty("geometry");
        var polygons = ReadPolygons(geometry);
        if (category == PointOfInterestCategory.Forest && MeasureHectares(polygons) < minForestHectares)
        {
            return null;
        }

        var element = $"{ReadTag(properties, "@type")}/{properties.GetProperty("@id").GetInt64()}";
        return new ParsedPointOfInterest(category, ReadTag(properties, "name"), element, geometry.GetRawText());
    }

    // The first rule that matches; an object with several of our tags (a park that is also a forest) gets one category.
    public static PointOfInterestCategory? ReadCategory(JsonElement properties)
    {
        var amenity = ReadTag(properties, "amenity");
        var leisure = ReadTag(properties, "leisure");
        var healthcare = ReadTag(properties, "healthcare");
        var access = ReadTag(properties, "access");
        if (ReadTag(properties, "shop") == "supermarket")
        {
            return PointOfInterestCategory.Supermarket;
        }

        if (amenity == "parcel_locker" && IsInPost(properties))
        {
            return PointOfInterestCategory.ParcelLocker;
        }

        if (ReadTag(properties, "highway") == "bus_stop" || ReadTag(properties, "railway") == "tram_stop")
        {
            return PointOfInterestCategory.TransitStop;
        }

        if (ReadTag(properties, "railway") is "station" or "halt" || ReadTag(properties, "station") == "subway")
        {
            return PointOfInterestCategory.RailStation;
        }

        if (amenity == "pharmacy")
        {
            return PointOfInterestCategory.Pharmacy;
        }

        if (leisure == "fitness_centre")
        {
            return PointOfInterestCategory.Gym;
        }

        if (IsSwimmingPool(leisure, ReadTag(properties, "sport"), ReadTag(properties, "name"), access))
        {
            return PointOfInterestCategory.SwimmingPool;
        }

        if (amenity == "cinema")
        {
            return PointOfInterestCategory.Cinema;
        }

        if (amenity is "bar" or "pub")
        {
            return PointOfInterestCategory.Bar;
        }

        if (amenity == "restaurant")
        {
            return PointOfInterestCategory.Restaurant;
        }

        if (amenity is "clinic" or "doctors" || healthcare == "clinic")
        {
            return PointOfInterestCategory.Clinic;
        }

        if (amenity == "hospital" || healthcare == "hospital")
        {
            return PointOfInterestCategory.Hospital;
        }

        if (amenity == "parking" && (access is null || !ClosedAccess.Contains(access)))
        {
            return PointOfInterestCategory.Parking;
        }

        if (ReadTag(properties, "man_made") == "works")
        {
            return PointOfInterestCategory.IndustrialWorks;
        }

        if (leisure == "park")
        {
            return PointOfInterestCategory.Park;
        }

        if (ReadTag(properties, "landuse") == "forest" || ReadTag(properties, "natural") == "wood")
        {
            return PointOfInterestCategory.Forest;
        }

        return null;
    }

    private static bool IsInPost(JsonElement properties) =>
        OperatorKeys.Any(key => ReadTag(properties, key)?.Contains("InPost", StringComparison.OrdinalIgnoreCase) == true);

    // A water park, a sports centre with swimming ("sport" may list several: "swimming;fitness"), or a pool with a name
    // that is not closed to the public; an unnamed pool is nearly always in a garden.
    private static bool IsSwimmingPool(string? leisure, string? sport, string? name, string? access) => leisure switch
    {
        "water_park" => true,
        "sports_centre" => sport?.Split(';').Contains("swimming") == true,
        "swimming_pool" => name is not null && (access is null || !ClosedAccess.Contains(access)),
        _ => false,
    };

    private static string? ReadTag(JsonElement properties, string key) =>
        properties.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    // The polygons of the geometry, each its outer ring first and then its holes, as [longitude, latitude] pairs (GeoJSON
    // order); a point is a polygon of one ring of one position.
    private static List<List<List<(double Longitude, double Latitude)>>> ReadPolygons(JsonElement geometry)
    {
        var coordinates = geometry.GetProperty("coordinates");
        var polygons = geometry.GetProperty("type").GetString() switch
        {
            "Point" => [[[ReadPosition(coordinates)]]],
            "Polygon" => [ReadPolygon(coordinates)],
            "MultiPolygon" => coordinates.EnumerateArray().Select(ReadPolygon).ToList(),
            var type => throw new FormatException($"Unexpected geometry {type}"),
        };
        if (polygons.Count == 0 || polygons.Any(p => p.Count == 0 || p.Any(r => r.Count == 0)))
        {
            throw new FormatException("Empty geometry");
        }

        return polygons;
    }

    private static List<List<(double Longitude, double Latitude)>> ReadPolygon(JsonElement polygon) =>
        polygon.EnumerateArray().Select(ReadRing).ToList();

    private static List<(double Longitude, double Latitude)> ReadRing(JsonElement ring) =>
        ring.EnumerateArray().Select(ReadPosition).ToList();

    private static (double Longitude, double Latitude) ReadPosition(JsonElement position) =>
        (position[0].GetDouble(), position[1].GetDouble());

    // Each polygon's outer ring less its holes.
    private static double MeasureHectares(List<List<List<(double Longitude, double Latitude)>>> polygons) =>
        polygons.Sum(p => MeasureSquareMetres(p[0]) - p.Skip(1).Sum(MeasureSquareMetres)) / SquareMetresPerHectare;

    // The shoelace formula on a local flat projection; its sign tells the direction of the ring, so only its size is kept.
    private static double MeasureSquareMetres(List<(double Longitude, double Latitude)> ring)
    {
        var metresPerLongitude = MetresPerDegree * Math.Cos(ring[0].Latitude * Math.PI / 180);
        var sum = 0.0;
        for (var i = 0; i + 1 < ring.Count; i++)
        {
            var (x1, y1) = (ring[i].Longitude * metresPerLongitude, ring[i].Latitude * MetresPerDegree);
            var (x2, y2) = (ring[i + 1].Longitude * metresPerLongitude, ring[i + 1].Latitude * MetresPerDegree);
            sum += (x1 * y2) - (x2 * y1);
        }

        return Math.Abs(sum) / 2;
    }
}
