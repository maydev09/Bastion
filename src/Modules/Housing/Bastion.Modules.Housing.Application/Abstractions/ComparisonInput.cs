using Bastion.Modules.Housing.Domain;

namespace Bastion.Modules.Housing.Application.Abstractions;

// A listed offer the statistics count, with what its cost comparison needs: rooms, an area, a point and a monthly cost in
// PLN. FlatId is the flat's first offer (the offer itself for a flat listed once), so the listings of one flat are told
// apart from the other offers.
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
}
