using Bastion.Modules.Housing.Application.Abstractions;
using Bastion.Modules.Housing.Application.RawCaptures;

namespace Bastion.Modules.Housing.Application.AnonymizeStoredData;

// Masks what was stored before the anonymization rules learned it (e.g. a phone number written as 600x100x200): the raw
// pages, the offers' titles and descriptions and their old values in the changes. Writes only what changes.
public sealed class AnonymizeStoredDataHandler(OfferSources sources, RawCaptureService rawCaptures, IOfferTextRepository texts)
{
    private const int BatchSize = 1000;

    public async Task<AnonymizeStoredDataResult> Handle(CancellationToken cancellationToken)
    {
        var captures = await rawCaptures.ListAsync(cancellationToken);
        int anonymizedPages = 0, failedPages = 0;
        foreach (var capture in captures)
        {
            var page = await rawCaptures.ReadAsync(capture, cancellationToken);
            if (page is null || !sources.TryGet(capture.SourceId, out var offerSource))
            {
                failedPages++;
                continue;
            }

            var anonymized = offerSource.Anonymize(page);
            if (!anonymized.Content.AsSpan().SequenceEqual(page.Content))
            {
                await rawCaptures.ReplaceAsync(capture, anonymized.Content, cancellationToken);
                anonymizedPages++;
            }
        }

        var anonymizedOffers = await AnonymizeOffersAsync(cancellationToken);
        var anonymizedChanges = await AnonymizeChangesAsync(cancellationToken);
        return new AnonymizeStoredDataResult(captures.Count, anonymizedPages, failedPages, anonymizedOffers, anonymizedChanges);
    }

    private async Task<int> AnonymizeOffersAsync(CancellationToken cancellationToken)
    {
        int afterId = 0, anonymized = 0;
        while (await texts.ListOfferTextsAsync(afterId, BatchSize, cancellationToken) is { Count: > 0 } batch)
        {
            afterId = batch[^1].Id;
            var changed = new List<StoredOfferText>();
            foreach (var text in batch)
            {
                if (sources.TryGet(text.Source, out var offerSource))
                {
                    var masked = text with
                    {
                        Title = offerSource.AnonymizeText(text.Title),
                        Description = Anonymize(offerSource, text.Description),
                    };
                    if (masked != text)
                    {
                        changed.Add(masked);
                    }
                }
            }

            await texts.UpdateOfferTextsAsync(changed, cancellationToken);
            anonymized += changed.Count;
        }

        return anonymized;
    }

    private async Task<int> AnonymizeChangesAsync(CancellationToken cancellationToken)
    {
        int afterId = 0, anonymized = 0;
        while (await texts.ListChangeTextsAsync(afterId, BatchSize, cancellationToken) is { Count: > 0 } batch)
        {
            afterId = batch[^1].Id;
            var changed = new List<StoredChangeText>();
            foreach (var text in batch)
            {
                if (sources.TryGet(text.Source, out var offerSource))
                {
                    var masked = text with
                    {
                        OldTitle = Anonymize(offerSource, text.OldTitle),
                        NewTitle = Anonymize(offerSource, text.NewTitle),
                        OldDescription = Anonymize(offerSource, text.OldDescription),
                        NewDescription = Anonymize(offerSource, text.NewDescription),
                    };
                    if (masked != text)
                    {
                        changed.Add(masked);
                    }
                }
            }

            await texts.UpdateChangeTextsAsync(changed, cancellationToken);
            anonymized += changed.Count;
        }

        return anonymized;
    }

    private static string? Anonymize(IOfferSource offerSource, string? text) =>
        text is null ? null : offerSource.AnonymizeText(text);
}
