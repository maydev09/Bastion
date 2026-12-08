using Bastion.Modules.Housing.Domain;

namespace Bastion.Modules.Housing.Application.Abstractions;

// A listed offer the statistics count, with what its cost comparison needs: rooms, an area, a point and a monthly cost in
// PLN, and the attributes the pricing model weighs (null: not known). FlatId is the flat's first offer (the offer itself for a
// flat listed once), so the listings of one flat are told apart from the other offers. DistrictId is the district, also when
// the offer lies in one of its neighborhoods (NeighborhoodId). Rent is the admin rent in Total; Title and Description are
// read only for PaysBillsSeparately, which the cost comparison sets from them and the rent.
public sealed record ComparisonInput
{
    public required int OfferId { get; init; }

    public required int FlatId { get; init; }

    public required int Rooms { get; init; }

    public required decimal AreaM2 { get; init; }

    public required decimal Latitude { get; init; }

    public required decimal Longitude { get; init; }

    public required decimal Total { get; init; }

    public required RentSource RentSource { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public Voivodeship? Voivodeship { get; init; }

    public int? PlaceId { get; init; }

    public int? DistrictId { get; init; }

    public int? NeighborhoodId { get; init; }

    public int? Floor { get; init; }

    public int? BuildingFloors { get; init; }

    public OfferFloorPosition? FloorPosition { get; init; }

    public int? BuildYear { get; init; }

    public BuildingType? BuildingType { get; init; }

    public Condition? Condition { get; init; }

    public Answer? Furnished { get; init; }

    public OfferSellerType? SellerType { get; init; }

    public Heating? Heating { get; init; }

    public string? Title { get; init; }

    public string? Description { get; init; }

    public decimal Rent { get; init; }

    public bool PaysBillsSeparately { get; init; }

    public IReadOnlyList<Feature> Features { get; init; } = [];
}
