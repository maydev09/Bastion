using Bastion.Modules.Housing.Application.Abstractions;
using Microsoft.Extensions.Options;

namespace Bastion.Modules.Housing.Application.Surroundings;

// The nearest point of interest of every category to every listed offer, in a straight line from the offer's point (a
// routing engine could later give walking times instead); PostGIS finds them (ADR 0022). A removed offer keeps the
// surroundings it had while it was listed. Only DerivedDataService calls this, one calculation at a time, so the field
// needs no lock.
public sealed class SurroundingsService(IPointOfInterestRepository repository, IOptions<SurroundingsOptions> options)
{
    // The points the stored surroundings were measured from, by offer, with the newest point of interest id they used (it
    // grows with every import). Most collecting runs add a few dozen offers, so a run measures only offers that are new or
    // moved; all of them after a new import or a restart.
    private (int NewestId, Dictionary<int, (double Latitude, double Longitude)> Points)? _measured;

    public async Task<SurroundingsResult> RecalculateAllAsync(CancellationToken cancellationToken)
    {
        if (await repository.GetNewestIdAsync(cancellationToken) is not { } newestId)
        {
            return new SurroundingsResult(0, 0);
        }

        var offers = await repository.ListOfferPointsAsync(cancellationToken);
        var measured = _measured is { } known && known.NewestId == newestId ? known.Points : [];
        var toMeasure = offers
            .Where(o => !measured.TryGetValue(o.OfferId, out var point) || point != (o.Latitude, o.Longitude))
            .ToList();
        var nearest = await repository.FindNearestAsync(toMeasure, options.Value.MaxDistanceKm * 1000.0, cancellationToken);
        await repository.SaveNearestAsync(toMeasure.Select(o => o.OfferId).ToList(), nearest, cancellationToken);
        _measured = (newestId, offers.ToDictionary(o => o.OfferId, o => (o.Latitude, o.Longitude)));
        return new SurroundingsResult(toMeasure.Count, nearest.Count);
    }
}
