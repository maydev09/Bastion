using Bastion.Modules.Housing.Application.Abstractions;
using Bastion.Modules.Housing.Application.DerivedData;
using Microsoft.Extensions.Options;

namespace Bastion.Modules.Housing.Application.ImportPointsOfInterest;

// The points of interest from a new OpenStreetMap extract replace the stored ones, then every offer gets its surroundings
// again. A failed download, an extract that breaks off or one with too few points changes nothing.
public sealed class ImportPointsOfInterestHandler(
    IPointOfInterestSource source,
    IPointOfInterestRepository repository,
    DerivedDataService derivedData,
    IOptions<ImportPointsOfInterestOptions> options,
    TimeProvider time)
{
    public const string Incomplete = "housing.pointsOfInterestIncomplete";

    // onlyWhenOld: a scheduled run imports only when the newest import is older than MaxAgeDays.
    public async Task<ImportPointsOfInterestOutcome> Handle(bool onlyWhenOld, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        if (onlyWhenOld
            && await repository.GetLastImportedAtAsync(cancellationToken) is { } importedAt
            && importedAt > time.GetUtcNow().AddDays(-settings.MaxAgeDays))
        {
            return new ImportPointsOfInterestOutcome(new ImportPointsOfInterestResult(true, 0, 0, 0), null);
        }

        var fetched = await source.FetchAsync(cancellationToken);
        if (fetched.Extract is not { } extract)
        {
            return new ImportPointsOfInterestOutcome(null, fetched.Failure);
        }

        await using (extract)
        {
            int count;
            try
            {
                count = await repository.ReplaceAsync(
                    extract.ReadAsync(cancellationToken), settings.MinPointsOfInterest, settings.SimplifyToleranceM, cancellationToken);
            }
            catch (PointOfInterestReadException e)
            {
                return new ImportPointsOfInterestOutcome(null, e.Failure);
            }

            if (count < settings.MinPointsOfInterest)
            {
                return new ImportPointsOfInterestOutcome(null, new Failure(
                    Incomplete,
                    $"The extract gave {count} points of interest, fewer than {settings.MinPointsOfInterest}",
                    FailureKind.Failed));
            }

            var derived = await derivedData.RecalculateAllAsync(cancellationToken);
            return new ImportPointsOfInterestOutcome(
                new ImportPointsOfInterestResult(false, count, extract.SkippedCount, derived.Surroundings.OfferCount), null);
        }
    }
}
