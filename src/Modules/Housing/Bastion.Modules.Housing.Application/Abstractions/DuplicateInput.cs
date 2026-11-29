namespace Bastion.Modules.Housing.Application.Abstractions;

// What an offer is matched with the other offers of its seller by; only offers whose detail page gave the seller and
// the point, with a place, rooms and an area. RemovedAt: when it was last seen, if it is removed.
public sealed record DuplicateInput
{
    public required int OfferId { get; init; }

    public required string SellerId { get; init; }

    public string? SellerReference { get; init; }

    public required int PlaceId { get; init; }

    public required int Rooms { get; init; }

    public required decimal AreaM2 { get; init; }

    public int? Floor { get; init; }

    public required decimal Latitude { get; init; }

    public required decimal Longitude { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public DateTimeOffset? RemovedAt { get; init; }
}
