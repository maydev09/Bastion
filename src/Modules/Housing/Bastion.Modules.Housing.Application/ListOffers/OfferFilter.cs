using System.Globalization;
using Bastion.Modules.Housing.Domain;

namespace Bastion.Modules.Housing.Application.ListOffers;

// What the offer list is narrowed to; an empty list or a null leaves that filter off.
// An offer without the filtered value (no price, no place) is left out.
public sealed record OfferFilter
{
    // The location: offers in any of the voivodeships, places or districts, or without a place (WithoutPlace).
    public IReadOnlyList<Voivodeship> Voivodeships { get; init; } = [];

    public IReadOnlyList<int> PlaceIds { get; init; } = [];

    // A district takes in its neighborhoods. A picked district or neighborhood narrows its place to the picked ones, and a
    // picked neighborhood narrows its district the same way.
    public IReadOnlyList<int> DistrictIds { get; init; } = [];

    public IReadOnlyList<int> NeighborhoodIds { get; init; } = [];

    // Offers whose location matched no place.
    public bool WithoutPlace { get; init; }

    public IReadOnlyList<PlaceSize> PlaceSizes { get; init; } = [];

    // Offers in places whose highest seat is any of them, e.g. villages that are municipality seats.
    public IReadOnlyList<PlaceRole> PlaceRoles { get; init; } = [];

    // The currency of the price bounds; an offer priced in euro is compared at the fixed rate (CurrencyRateOptions).
    public const Currency PriceCurrency = Currency.Pln;

    // Bounds are inclusive.
    public decimal? PriceMin { get; init; }

    public decimal? PriceMax { get; init; }

    // In PriceCurrency and rounded to two decimals, as an offer carries its price per m².
    public decimal? PricePerM2Min { get; init; }

    public decimal? PricePerM2Max { get; init; }

    // The total monthly cost (price plus admin rent) in PriceCurrency; an offer without one is left out.
    public decimal? TotalCostMin { get; init; }

    public decimal? TotalCostMax { get; init; }

    // How far the monthly cost lies above (+) or below (−) the typical cost of similar offers nearby, in percent
    // (CostComparisonItem.DifferencePercent); an offer without a comparison is left out.
    public decimal? CostDifferencePercentMin { get; init; }

    public decimal? CostDifferencePercentMax { get; init; }

    // The comparables of this offer: the similar offers nearby its cost comparison is made of.
    public int? ComparableTo { get; init; }

    public decimal? AreaMin { get; init; }

    public decimal? AreaMax { get; init; }

    // The room counts: offers with any of Rooms, or with at least RoomsMin (e.g. 1, 2 or 4 and more).
    public IReadOnlyList<int> Rooms { get; init; } = [];

    public int? RoomsMin { get; init; }

    // Offers whose page says any of these (NotStated: the page says nothing); an offer not known yet is left out.
    public IReadOnlyList<Answer> Furnished { get; init; } = [];

    // Offers whose detail page has the value, e.g. any of the building types. With the attribute in NotStated, also offers
    // whose fetched page does not state it (an offer still without its page is never "not stated").
    public IReadOnlyList<BuildingType> BuildingTypes { get; init; } = [];

    public IReadOnlyList<Condition> Conditions { get; init; } = [];

    public IReadOnlyList<OfferWindowFrame> WindowFrames { get; init; } = [];

    public IReadOnlyList<OfferBuildingMaterial> BuildingMaterials { get; init; } = [];

    public IReadOnlyList<OfferEnergyCertificate> EnergyCertificates { get; init; } = [];

    public IReadOnlyList<DetailField> NotStated { get; init; } = [];

    // Yes or No as the page says, NotStated: a fetched page that does not say; any of them.
    public IReadOnlyList<Answer> RentToStudents { get; init; } = [];

    public IReadOnlyList<OfferSellerType> SellerTypes { get; init; } = [];

    // Bounds are inclusive; an offer without the value is left out.
    public int? BuildYearMin { get; init; }

    public int? BuildYearMax { get; init; }

    // -1 is the cellar, 0 the ground floor; a flat above the 10th floor without a number counts as 11.
    public int? FloorMin { get; init; }

    public int? FloorMax { get; init; }

    // Flats under the roof, which the portal gives no floor number.
    public bool Attic { get; init; }

    // Offers with all of them, or with any of them (FeatureMatch).
    public IReadOnlyList<Feature> Features { get; init; } = [];

    public FeatureMatch FeatureMatch { get; init; } = FeatureMatch.All;

    // Offers whose fetched detail page mentions none of them (a page lists only the amenities a flat has).
    public IReadOnlyList<Feature> WithoutFeatures { get; init; } = [];

    // Offers Bastion first saw at or after this moment (created_at, not the portal's date), so an offer
    // published earlier but collected later still counts as new.
    public DateTimeOffset? AddedSince { get; init; }

    // Leaves this offer out, e.g. to compare an offer with the others.
    public int? ExcludeOffer { get; init; }

    // Offers with (true) or without (false) any recorded change.
    public bool? Changed { get; init; }

    // Offers whose recorded history has a lower price than the one before.
    public bool PriceCut { get; init; }

    // Offers whose recorded history has a higher price than the one before.
    public bool PriceRaised { get; init; }

    // Offers whose detail page was fetched (true) or not yet (false); see OfferListItem.DetailsFetchedAt.
    public bool? DetailsFetched { get; init; }

    // Offers whose monthly cost takes its rent from any of these sources.
    public IReadOnlyList<RentSource> RentSources { get; init; } = [];

    // Offers whose pin is the flat's exact point (true) or a point within a radius (false); an offer without its detail page
    // is left out.
    public bool? ExactLocation { get; init; }

    // Offers the statistics count, and offers they leave out for any of ExclusionReasons, joined with OR; see
    // OfferListItem.StatisticsExclusion. With neither, every offer.
    public bool CountedInStatistics { get; init; }

    public IReadOnlyList<StatisticsExclusionReason> ExclusionReasons { get; init; } = [];

    // The filter as the /offers query, with the keys of OfferFilterQuery (e.g. "place=12&rooms=2"); a filter that is off is
    // left out. A test sends the query back to /offers, so a key that differs from the API shows up there.
    public string ToQuery()
    {
        var query = new List<string>();
        void Add(string key, object? value)
        {
            var text = value switch
            {
                null => null,
                bool b => b ? "true" : "false",
                decimal d => d.ToString(CultureInfo.InvariantCulture),
                DateTimeOffset t => t.ToString("O", CultureInfo.InvariantCulture),
                _ => Convert.ToString(value, CultureInfo.InvariantCulture),
            };
            if (text is not null)
            {
                query.Add($"{key}={Uri.EscapeDataString(text)}");
            }
        }

        void AddEach<T>(string key, IEnumerable<T> values)
        {
            foreach (var value in values)
            {
                Add(key, value);
            }
        }

        AddEach("voivodeship", Voivodeships);
        AddEach("place", PlaceIds);
        AddEach("district", DistrictIds);
        AddEach("neighborhood", NeighborhoodIds);
        Add("withoutPlace", WithoutPlace ? true : null);
        AddEach("size", PlaceSizes);
        AddEach("role", PlaceRoles);
        AddEach("feature", Features);
        Add("featureMatch", FeatureMatch == FeatureMatch.All ? null : FeatureMatch);
        AddEach("withoutFeature", WithoutFeatures);
        Add("priceMin", PriceMin);
        Add("priceMax", PriceMax);
        Add("pricePerM2Min", PricePerM2Min);
        Add("pricePerM2Max", PricePerM2Max);
        Add("totalCostMin", TotalCostMin);
        Add("totalCostMax", TotalCostMax);
        Add("costDifferencePercentMin", CostDifferencePercentMin);
        Add("costDifferencePercentMax", CostDifferencePercentMax);
        Add("comparableTo", ComparableTo);
        Add("areaMin", AreaMin);
        Add("areaMax", AreaMax);
        AddEach("rooms", Rooms);
        Add("roomsMin", RoomsMin);
        AddEach("furnished", Furnished);
        AddEach("buildingType", BuildingTypes);
        AddEach("condition", Conditions);
        AddEach("windowFrame", WindowFrames);
        AddEach("buildingMaterial", BuildingMaterials);
        AddEach("energyCertificate", EnergyCertificates);
        AddEach("notStated", NotStated);
        AddEach("rentToStudents", RentToStudents);
        AddEach("sellerType", SellerTypes);
        Add("buildYearMin", BuildYearMin);
        Add("buildYearMax", BuildYearMax);
        Add("floorMin", FloorMin);
        Add("floorMax", FloorMax);
        Add("attic", Attic ? true : null);
        Add("addedSince", AddedSince);
        Add("changed", Changed);
        Add("priceCut", PriceCut ? true : null);
        Add("priceRaised", PriceRaised ? true : null);
        Add("detailsFetched", DetailsFetched);
        AddEach("rentSource", RentSources);
        Add("exactLocation", ExactLocation);
        Add("countedInStatistics", CountedInStatistics ? true : null);
        AddEach("exclusionReason", ExclusionReasons);
        Add("excludeOffer", ExcludeOffer);
        return string.Join('&', query);
    }
}
