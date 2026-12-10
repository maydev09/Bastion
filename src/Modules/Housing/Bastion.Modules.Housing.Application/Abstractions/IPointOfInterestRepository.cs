using Bastion.Modules.Housing.Domain;

namespace Bastion.Modules.Housing.Application.Abstractions;

public interface IPointOfInterestRepository
{
    // When the last import that stored points of interest ended (the job's run history); null before the first one.
    Task<DateTimeOffset?> GetLastImportedAtAsync(CancellationToken cancellationToken);

    // Loads the points into a temporary table as they come, then, when at least minCount could be read, replaces the
    // stored points of interest (and with them the offers' nearest ones) in one transaction; with fewer, nothing changes.
    // Outlines are simplified so that no point moves more than simplifyToleranceM; a shape the database cannot read is
    // skipped.
    Task<PointOfInterestReplaceResult> ReplaceAsync(
        IAsyncEnumerable<ParsedPointOfInterest> points, int minCount, double simplifyToleranceM, CancellationToken cancellationToken);

    // The nearest point of interest of every category to each offer's point, in a straight line (to an area's edge, 0 inside
    // it); a category with none within maxDistanceM is left out.
    Task<IReadOnlyList<OfferPointOfInterest>> FindNearestAsync(
        IReadOnlyList<OfferPoint> offers, double maxDistanceM, CancellationToken cancellationToken);

    // Every listed offer with a point and no stored surroundings; none while no points of interest are stored.
    Task<IReadOnlyList<OfferPoint>> ListUnmeasuredOfferPointsAsync(CancellationToken cancellationToken);

    // Stores the nearest points of interest measured from the offers' points; an offer that has moved since, or a point of
    // interest an import has replaced since, gets no row (it is measured again next time).
    Task SaveNearestAsync(
        IReadOnlyList<OfferPoint> offers, IReadOnlyList<OfferPointOfInterest> nearest, CancellationToken cancellationToken);
}
