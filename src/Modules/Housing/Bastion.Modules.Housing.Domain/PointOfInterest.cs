namespace Bastion.Modules.Housing.Domain;

// Table housing.point_of_interest: a shop, stop, park... from OpenStreetMap. OsmElement is its element there ("node/123",
// "way/456", "relation/789"). Geom: its point or area as GeoJSON in longitude and latitude (WGS 84), as OpenStreetMap gives
// it; the database stores it as a PostGIS geometry in metres (EPSG:2180) and does all measuring, so the code only carries
// the text from the extract to the database.
public sealed record PointOfInterest(PointOfInterestCategory Category, string? Name, string OsmElement, string Geom)
{
    public int Id { get; init; }
}
