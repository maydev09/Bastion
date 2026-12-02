using Bastion.Modules.Housing.Domain;

namespace Bastion.Modules.Housing.Application.ListOffers;

// How many offers each filter choice would show with the other filters as they are.
// A choice of a group that joins its choices with OR (location, place size and role, amenities matched by any) is counted
// without the group's own choices; amenities matched by all are counted on top of the picked ones.
// A value missing from a map matches no offer. "Not stated" counts only offers whose detail page was fetched.
public sealed record OfferFacets
{
    // The offers that match the whole filter, as the list counts them.
    public required int Total { get; init; }

    // Place and voivodeship choices form one group.
    public required IReadOnlyDictionary<Voivodeship, int> Voivodeships { get; init; }

    public required int WithoutPlace { get; init; }

    // The districts and neighborhoods of the picked places, by id; a district counts the offers of its neighborhoods too.
    public required IReadOnlyDictionary<int, int> Districts { get; init; }

    public required IReadOnlyDictionary<PlaceSize, int> PlaceSizes { get; init; }

    public required IReadOnlyDictionary<PlaceRole, int> PlaceRoles { get; init; }

    public required IReadOnlyDictionary<Answer, int> Furnished { get; init; }

    public required IReadOnlyDictionary<BuildingType, int> BuildingTypes { get; init; }

    public required IReadOnlyDictionary<Condition, int> Conditions { get; init; }

    public required IReadOnlyDictionary<OfferWindowFrame, int> WindowFrames { get; init; }

    public required IReadOnlyDictionary<OfferBuildingMaterial, int> BuildingMaterials { get; init; }

    public required IReadOnlyDictionary<OfferEnergyCertificate, int> EnergyCertificates { get; init; }

    // The offers whose fetched page does not state the attribute, counted under the filter without the attribute's own choices.
    public required IReadOnlyDictionary<DetailField, int> NotStated { get; init; }

    // Yes and No as the pages say, NotStated for fetched pages that do not say.
    public required IReadOnlyDictionary<Answer, int> RentToStudents { get; init; }

    public required IReadOnlyDictionary<OfferSellerType, int> SellerTypes { get; init; }

    public required int Attic { get; init; }

    public required IReadOnlyDictionary<Feature, int> Features { get; init; }

    // The offers whose fetched page does not mention the amenity.
    public required IReadOnlyDictionary<Feature, int> WithoutFeatures { get; init; }

    public required int Changed { get; init; }

    public required int Unchanged { get; init; }

    public required int PriceCut { get; init; }

    public required int PriceRaised { get; init; }

    // Offers whose detail page was fetched, and those still without it.
    public required int DetailsFetched { get; init; }

    public required int WithoutDetails { get; init; }

    public required IReadOnlyDictionary<RentSource, int> RentSources { get; init; }

    // Offers pinned at the flat's exact point, those pinned within a radius, and those whose radius is not known yet (no
    // detail page); all three together are what the filter shows without a choice of pin.
    public required int ExactLocation { get; init; }

    public required int ApproximateLocation { get; init; }

    public required int UnknownLocation { get; init; }

    // Offers the statistics count, and those they leave out by reason (see OfferListItem.StatisticsExclusion).
    public required int CountedInStatistics { get; init; }

    public required IReadOnlyDictionary<StatisticsExclusionReason, int> ExclusionReasons { get; init; }

    // For each asked moment, in the order asked, how many offers Bastion first saw since then (e.g. the last visit).
    public required IReadOnlyList<int> AddedSince { get; init; }

    // The prices (PLN), prices per m² (PLN) and areas under the other filters, so the chosen range can be seen
    // against all of them; null when no offer has the value.
    public Histogram? Price { get; init; }

    public Histogram? PricePerM2 { get; init; }

    public Histogram? AreaM2 { get; init; }

    // The total monthly costs (PLN) under the other filters.
    public Histogram? TotalCost { get; init; }
}
