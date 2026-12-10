using Bastion.Modules.Housing.Application.Abstractions;
using Microsoft.Extensions.Options;

namespace Bastion.Modules.Housing.Application.Surroundings;

// The nearest point of interest of every category to every listed offer, in a straight line from the offer's point (a
// routing engine could later give walking times instead); PostGIS finds them (ADR 0022). Only offers without stored
// surroundings are measured: new ones, moved ones (moving clears them) and, after an import of points of interest, all
// of them (the import clears them). A removed offer keeps the surroundings it had while it was listed.
public sealed class SurroundingsService(IPointOfInterestRepository repository, IOptions<SurroundingsOptions> options)
{
    public async Task<SurroundingsResult> RecalculateAllAsync(CancellationToken cancellationToken)
    {
        var offers = await repository.ListUnmeasuredOfferPointsAsync(cancellationToken);
        var nearest = await repository.FindNearestAsync(offers, options.Value.MaxDistanceKm * 1000.0, cancellationToken);
        await repository.SaveNearestAsync(offers, nearest,cancellationToken);
        return new SurroundingsResult(offers.Count, nearest.Count);
    }
}
