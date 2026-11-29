using Bastion.Modules.Housing.Domain;

namespace Bastion.Modules.Housing.Application.Abstractions;

// One listed offer as the statistics read it: the values they summarize and the groups it falls into.
public sealed record StatisticsRow
{
    public decimal? Price { get; init; }

    public Currency? PriceCurrency { get; init; }

    public decimal? AreaM2 { get; init; }

    public int? Rooms { get; init; }

    public int? PlaceId { get; init; }

    public string? PlaceName { get; init; }

    public PlaceKind? PlaceKind { get; init; }

    public int? Population { get; init; }

    public Voivodeship? Voivodeship { get; init; }

    // The district, also of an offer in one of its neighborhoods; NeighborhoodId is then that neighborhood.
    public int? DistrictId { get; init; }

    public string? DistrictName { get; init; }

    public int? NeighborhoodId { get; init; }

    public BuildingType? BuildingType { get; init; }

    public int? BuildYear { get; init; }

    public int? Floor { get; init; }

    public Answer? Furnished { get; init; }

    // The offer's monthly cost (housing.monthly_cost); all null when it has none.
    public decimal? Rent { get; init; }

    public RentSource? RentSource { get; init; }

    public decimal? TotalCost { get; init; }

    public Currency? CostCurrency { get; init; }

    // The portal's first date of the offer, or ours when the portal gives none.
    public DateTimeOffset ListedSince { get; init; }

    public StatisticsExclusionReason? ExclusionReason { get; init; }
}
