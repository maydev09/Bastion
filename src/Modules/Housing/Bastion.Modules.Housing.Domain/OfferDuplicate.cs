namespace Bastion.Modules.Housing.Domain;

// Table housing.offer_duplicate: an offer that lists the flat of an earlier offer (FirstOfferId, the flat's first offer)
// of the same seller, and why they were matched.
public sealed record OfferDuplicate(int OfferId, int FirstOfferId, OfferDuplicateReason Reason, DateTimeOffset CalculatedAt);
