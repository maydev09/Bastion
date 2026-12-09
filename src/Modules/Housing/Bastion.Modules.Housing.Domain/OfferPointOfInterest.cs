namespace Bastion.Modules.Housing.Domain;

// Table housing.offer_point_of_interest: the nearest point of interest of a category to an offer's point, in a straight
// line; Latitude and Longitude are the nearest of its points (on the edge of an area). A category with none within the
// search radius has no row.
public sealed record OfferPointOfInterest(
    int OfferId,
    PointOfInterestCategory Category,
    int PointOfInterestId,
    int DistanceM,
    double Latitude,
    double Longitude);
