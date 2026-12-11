using Bastion.Modules.Housing.Domain;

namespace Bastion.Modules.Housing.Application.ListOffers;

public sealed record OfferListItem
{
    public required int Id { get; init; }

    public required Source Source { get; init; }

    public required string Title { get; init; }

    // The offer on its portal.
    public required string Url { get; init; }

    // The offer's card in the Bastion UI, on the address the request came to; set by the API.
    public string? CardUrl { get; init; }

    public required PropertyType PropertyType { get; init; }

    public required Transaction Transaction { get; init; }

    public decimal? Price { get; init; }

    public Currency? PriceCurrency { get; init; }

    // The price before the last recorded price change, so the list can show a cut or a rise; null without one.
    public decimal? PreviousPrice { get; init; }

    // How many other listings the offer's flat has by the same seller, removed ones included (see Listings): the list shows
    // a flat listed more than once as one offer, its newest listing. 0 for a flat listed once.
    public int OtherListingCount { get; init; }

    // The portal's first date of the flat's first listing (ours when the portal gives none), when this offer is a later
    // listing of a flat; null otherwise: the flat has been on the market since then.
    public DateTimeOffset? FlatListedSince { get; init; }

    public decimal? AreaM2 { get; init; }

    // In PriceCurrency; null without a price or an area.
    public decimal? PricePerM2 { get; init; }

    // The price per m² in PLN, as the filters, sort orders and statistics count it (a price in euro at the fixed rate).
    public decimal? PricePerM2Pln { get; init; }

    public int? Rooms { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public required DateTimeOffset UpdatedAt { get; init; }

    public DateTimeOffset? ExternalCreatedAt { get; init; }

    public DateTimeOffset? ExternalUpdatedAt { get; init; }

    public decimal? Rent { get; init; }

    public Currency? RentCurrency { get; init; }

    // What the offer costs a month: the price plus the admin rent, and where the rent comes from; null without a price,
    // or when the rent needs an estimate that cannot be made.
    public MonthlyCostItem? MonthlyCost { get; init; }

    public Answer? Furnished { get; init; }

    // Why the statistics leave the offer out; null for an offer they count.
    public StatisticsExclusionItem? StatisticsExclusion { get; init; }

    // The monthly cost against similar offers nearby; null for an offer the statistics leave out or with too few of them.
    public CostComparisonItem? CostComparison { get; init; }

    public decimal? Deposit { get; init; }

    public Currency? DepositCurrency { get; init; }

    public DateOnly? AvailableFrom { get; init; }

    public int? Floor { get; init; }

    // Where the flat lies when the page gives no floor number (Floor is then null).
    public OfferFloorPosition? FloorPosition { get; init; }

    // Who lists the offer (from its detail page).
    public OfferSellerType? SellerType { get; init; }

    // How the flat is heated (from its detail page): with its own gas or electric heating the tenant usually pays for heating
    // on top of MonthlyCost.
    public Heating? Heating { get; init; }

    // From BuildingFloors to Features only on the offer card (GetAsync); the list does not show them.
    public int? BuildingFloors { get; init; }

    public int? BuildYear { get; init; }

    public BuildingType? BuildingType { get; init; }

    public Condition? Condition { get; init; }

    public OfferWindowFrame? WindowFrame { get; init; }

    public OfferBuildingMaterial? BuildingMaterial { get; init; }

    public OfferEnergyCertificate? EnergyCertificate { get; init; }

    // Whether the seller also rents to students; null when the page does not say.
    public Answer? RentToStudents { get; init; }

    public decimal? Latitude { get; init; }

    public decimal? Longitude { get; init; }

    public int? LocationRadiusM { get; init; }

    public string? Description { get; init; }

    // Null on the list: it does not load them.
    public IReadOnlyList<Feature>? Features { get; init; }

    // When the detail page was last fetched; null while it never was. Also on the list.
    public DateTimeOffset? DetailsFetchedAt { get; init; }

    public int? PlaceId { get; init; }

    public string? PlaceName { get; init; }

    public PlaceKind? PlaceKind { get; init; }

    public PlaceSize? PlaceSize { get; init; }

    public PlaceRole? PlaceRole { get; init; }

    public Voivodeship? Voivodeship { get; init; }

    public string? County { get; init; }

    public string? Municipality { get; init; }

    // The district of the place and the neighborhood inside it, as the portal names them; both null when not known.
    public string? District { get; init; }

    public string? Neighborhood { get; init; }

    public int? Population { get; init; }

    public int? PopulationYear { get; init; }

    public PlaceSource? PopulationSource { get; init; }

    // Nearest places by tier (see NearbyTier), each tier nearest first.
    public IReadOnlyList<NearbyPlace> Nearby { get; init; } = [];

    // Only on the offer card (null on the list); newest first.
    public IReadOnlyList<OfferChange>? Changes { get; init; }

    // Only on the offer card (null on the list): every listing of the same flat by its seller (this one included), the first seen first: the
    // flat posted twice under the seller's same number, or listed again after an earlier listing was removed. Empty when the
    // flat has no other listing. The statistics count the flat once.
    public IReadOnlyList<FlatListing>? Listings { get; init; }

    // Only on the offer card: its nearest points of interest; null before the first import of them.
    public OfferSurroundings? Surroundings { get; init; }
}
