using Bastion.Modules.Housing.Domain;

namespace Bastion.Modules.Housing.Application.OfferDuplicates;

// The offers checked, the flats listed more than once, and the offers that list a flat an earlier offer lists, by reason;
// a reason no offer has is missing.
public sealed record OfferDuplicateResult(int CheckedCount, int FlatCount, IReadOnlyDictionary<OfferDuplicateReason, int> Duplicates);
