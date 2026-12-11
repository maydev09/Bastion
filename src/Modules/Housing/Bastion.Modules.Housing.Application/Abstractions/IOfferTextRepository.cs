namespace Bastion.Modules.Housing.Application.Abstractions;

// The texts read from portal pages and stored with the offers: titles and descriptions, also the old ones in the changes.
public interface IOfferTextRepository
{
    // Ordered by id, the first `count` after `afterId`.
    Task<IReadOnlyList<StoredOfferText>> ListOfferTextsAsync(int afterId, int count, CancellationToken cancellationToken);

    Task UpdateOfferTextsAsync(IReadOnlyList<StoredOfferText> texts, CancellationToken cancellationToken);

    // Only changes of a title or a description; ordered by id, the first `count` after `afterId`.
    Task<IReadOnlyList<StoredChangeText>> ListChangeTextsAsync(int afterId, int count, CancellationToken cancellationToken);

    Task UpdateChangeTextsAsync(IReadOnlyList<StoredChangeText> texts, CancellationToken cancellationToken);
}
