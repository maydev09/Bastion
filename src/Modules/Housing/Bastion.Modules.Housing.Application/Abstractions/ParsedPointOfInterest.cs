using Bastion.Modules.Housing.Domain;

namespace Bastion.Modules.Housing.Application.Abstractions;

// A shop, stop, park... as read from the OpenStreetMap extract, on its way to housing.point_of_interest. OsmElement is its
// element there ("node/123", "way/456", "relation/789"). GeoJson: its point or area in longitude and latitude (WGS 84), as
// OpenStreetMap gives it; the database turns it into a geometry in metres (EPSG:2180) and does all measuring.
public sealed record ParsedPointOfInterest(PointOfInterestCategory Category, string? Name, string OsmElement, string GeoJson);
