using Bastion.Modules.Housing.Application.Places;
using Bastion.Modules.Housing.Domain;

namespace Bastion.Modules.Housing.Application.Abstractions;

// One listed offer as the ranking reads it: the stored values the preferences are scored on.
public sealed record RankingRow
{
    public int Id { get; init; }

    // The price plus the admin rent a month in PLN; null without a monthly cost.
    public decimal? TotalCostPln { get; init; }

    // Incomplete: bills or the admin rent come on top by amounts the offer does not state, so TotalCostPln is not the cost.
    public MonthlyCostCertainty? Certainty { get; init; }

    public decimal? PricePln { get; init; }

    public decimal? AreaM2 { get; init; }

    public int? Rooms { get; init; }

    // A flat above the 10th floor without a number counts as 11.
    public int? Floor { get; init; }

    public int? BuildYear { get; init; }

    public BuildingType? BuildingType { get; init; }

    public Condition? Condition { get; init; }

    public Heating? Heating { get; init; }

    public OfferSellerType? SellerType { get; init; }

    public Answer? Furnished { get; init; }

    public Answer? RentToStudents { get; init; }

    // Whether the detail page, which lists the amenities, was fetched: before it an amenity is not known.
    public bool DetailsFetched { get; init; }

    // The value-for-money score; null without a cost comparison.
    public int? Score { get; init; }

    // The amenities the detail page lists, as stored in housing.offer_feature.
    public int[] FeatureIds { get; init; } = [];

    public decimal? Latitude { get; init; }

    public decimal? Longitude { get; init; }

    // How far the real place may be from the pin, in metres; 0 for an exact pin.
    public int? LocationRadiusM { get; init; }

    // Whether the offer's surroundings (housing.offer_point_of_interest) are measured: before it no distance is known.
    public bool SurroundingsMeasured { get; init; }

    // Of the categories the ranking asked for, those with a point of interest within the search radius and the distance to
    // the nearest of each, in the same order.
    public int[] NearestCategoryIds { get; init; } = [];

    public int[] NearestDistancesM { get; init; } = [];

    // Whether the offer's place has a point, so its distances to bigger places are known.
    public bool PlaceLocated { get; init; }

    public PlaceKind? PlaceKind { get; init; }

    public PlaceRole? PlaceRole { get; init; }

    public int? Population { get; init; }

    // From the offer's place to the nearest place of each tier (housing.place_nearby, rank 1), in the same order. A tier the
    // place meets itself has no row: Warszawa is its own metropolis.
    public int[] NearbyTierIds { get; init; } = [];

    public decimal[] NearbyKms { get; init; } = [];

    public bool HasFeature(Feature feature) => FeatureIds.Contains((int)feature);

    // Null when the category has no point of interest within the search radius.
    public int? FindNearestDistanceM(PointOfInterestCategory category)
    {
        var index = Array.IndexOf(NearestCategoryIds, (int)category);
        return index >= 0 ? NearestDistancesM[index] : null;
    }

    // 0 when the place meets the tier itself; null when the place is not known, has no point, or lacks the row for another
    // reason (its nearby places not computed yet).
    public decimal? FindCityKm(NearbyTier tier, int metropolisMinPopulation)
    {
        if (!PlaceLocated)
        {
            return null;
        }

        var index = Array.IndexOf(NearbyTierIds, (int)tier);
        if (index >= 0)
        {
            return NearbyKms[index];
        }

        return NearbyPlaces.IsMetBy(tier, PlaceKind, PlaceRole, Population, metropolisMinPopulation) ? 0 : null;
    }
}
