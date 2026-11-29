namespace Bastion.Modules.Housing.Domain;

// Why an offer lists the same flat as an earlier offer of the same seller (both near each other, with the same place,
// rooms, floor and nearly the same area). Stored as integer in housing.offer_duplicate.reason; never change the values.
public enum OfferDuplicateReason
{
    // The seller gave both the same number of their own (an agency's reference).
    SameReference = 1,

    // The earlier offer was removed before the later one came, and their descriptions are nearly the same: listed again.
    // Agencies give a listing that comes again a new reference, so only the text tells.
    SimilarDescription = 2,
}
