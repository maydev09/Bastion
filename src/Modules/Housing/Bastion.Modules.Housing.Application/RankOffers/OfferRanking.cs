namespace Bastion.Modules.Housing.Application.RankOffers;

// One page of the offers ranked for a person. MatchingCount offers matched the filter, DroppedCount of them broke a Must or
// MustNot, TotalCount were ranked; Method says how.
public sealed record OfferRanking(
    string Method,
    int MatchingCount,
    int DroppedCount,
    int TotalCount,
    int Page,
    int PageSize,
    IReadOnlyList<RankedOffer> Items);
