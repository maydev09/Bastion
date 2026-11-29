using Bastion.Modules.Housing.Domain;

namespace Bastion.Modules.Housing.Application.ListOffers;

// One listing of a flat on the offer card (see OfferListItem.Listings). Reason: why it was matched with the flat's first
// listing; null for that first one. RemovedAt: when it was last seen, if it is removed.
public sealed record FlatListing
{
    public required int Id { get; init; }

    public required string Url { get; init; }

    public decimal? Price { get; init; }

    public Currency? PriceCurrency { get; init; }

    public DateTimeOffset? ExternalCreatedAt { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public DateTimeOffset? RemovedAt { get; init; }

    public OfferDuplicateReason? Reason { get; init; }
}
