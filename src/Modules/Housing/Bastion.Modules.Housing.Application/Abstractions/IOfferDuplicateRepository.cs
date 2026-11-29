using Bastion.Modules.Housing.Domain;

namespace Bastion.Modules.Housing.Application.Abstractions;

public interface IOfferDuplicateRepository
{
    // Every offer, also a removed one (an offer listed again joins it), that DuplicateInput can describe.
    Task<IReadOnlyList<DuplicateInput>> ListInputsAsync(CancellationToken cancellationToken);

    // The descriptions of these offers; an offer without one is missing.
    Task<IReadOnlyDictionary<int, string>> ListDescriptionsAsync(IReadOnlyList<int> offerIds, CancellationToken cancellationToken);

    // The stored duplicates become these: an offer without one loses its row, a row whose values do not change keeps its
    // calculated_at.
    Task ReplaceAsync(IReadOnlyList<OfferDuplicate> duplicates, CancellationToken cancellationToken);
}
