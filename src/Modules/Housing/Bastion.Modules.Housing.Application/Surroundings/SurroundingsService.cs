using Bastion.Modules.Housing.Application.Abstractions;
using Microsoft.Extensions.Options;

namespace Bastion.Modules.Housing.Application.Surroundings;

// The nearest point of interest of every category to every listed offer, in a straight line from the offer's point (a
// routing engine could later give walking times instead); PostGIS finds them (ADR 0022). Only offers without stored
// surroundings are measured: new ones, moved ones (moving clears them) and, after an import of points of interest, all
// of them (the import clears them). A removed offer keeps the surroundings it had while it was listed.
public sealed class SurroundingsService(IPointOfInterestRepository repository, IOptions<SurroundingsOptions> options)
{
    // Offers measured and saved at a time (some 8 000 rows): every statement stays short also on a slow server, and a run
    // that stops midway keeps the batches it saved; the rest stays unmeasured for the next run.
    private const int BatchSize = 500;

    public async Task<SurroundingsResult> RecalculateAllAsync(CancellationToken cancellationToken)
    {
        var offers = await repository.ListUnmeasuredOfferPointsAsync(cancellationToken);
        var nearestCount = 0;
        foreach (var batch in offers.Chunk(BatchSize))
        {
            var nearest = await repository.FindNearestAsync(batch, options.Value.MaxDistanceKm * 1000.0, cancellationToken);
            await repository.SaveNearestAsync(batch, nearest, cancellationToken);
            nearestCount += nearest.Count;
        }

        return new SurroundingsResult(offers.Count, nearestCount);
    }
}
