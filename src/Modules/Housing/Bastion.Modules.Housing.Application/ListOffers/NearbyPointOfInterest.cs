using Bastion.Modules.Housing.Domain;

namespace Bastion.Modules.Housing.Application.ListOffers;

// DistanceM: in a straight line from the offer's point to the nearest point of it (the edge of an area such as a forest).
// Latitude and Longitude: that point. OsmElement: its element on openstreetmap.org ("way/456").
public sealed record NearbyPointOfInterest(
    PointOfInterestCategory Category, string? Name, string OsmElement, int DistanceM, double Latitude, double Longitude);
