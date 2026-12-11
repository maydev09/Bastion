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

    public bool HasFeature(Feature feature) => FeatureIds.Contains((int)feature);
}
