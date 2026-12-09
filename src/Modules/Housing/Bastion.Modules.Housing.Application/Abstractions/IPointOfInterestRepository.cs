using Bastion.Modules.Housing.Domain;

namespace Bastion.Modules.Housing.Application.Abstractions;

public interface IPointOfInterestRepository
{
    // When the last import that stored points of interest ended (the job's run history); null before the first one.
    Task<DateTimeOffset?> GetLastImportedAtAsync(CancellationToken cancellationToken);

    // The highest id of the stored points of interest: it grows with every import, so it tells one import from another.
    // Null when none are stored.
    Task<int?> GetNewestIdAsync(CancellationToken cancellationToken);

    // Loads the points into a temporary table as they come, then, when there are at least minCount, replaces the stored
    // points of interest (and with them the offers' nearest ones) in one transaction; with fewer, nothing changes.
    // Outlines are simplified so that no point moves more than simplifyToleranceM. Returns how many were loaded.
    Task<int> ReplaceAsync(
        IAsyncEnumerable<PointOfInterest> points, int minCount, double simplifyToleranceM, CancellationToken cancellationToken);

    // The nearest point of interest of every category to each offer's point, in a straight line (to an area's edge, 0 inside
    // it); a category with none within maxDistanceM is left out.
    Task<IReadOnlyList<OfferPointOfInterest>> FindNearestAsync(
        IReadOnlyList<OfferPoint> offers, double maxDistanceM, CancellationToken cancellationToken);

    // Every listed offer with a point.
    Task<IReadOnlyList<OfferPoint>> ListOfferPointsAsync(CancellationToken cancellationToken);

    // Stores the nearest points of interest of the offers; an offer of offerIds loses a category not in nearest. A row
    // whose values do not change is not written.
    Task SaveNearestAsync(IReadOnlyList<int> offerIds, IReadOnlyList<OfferPointOfInterest> nearest, CancellationToken cancellationToken);
}
