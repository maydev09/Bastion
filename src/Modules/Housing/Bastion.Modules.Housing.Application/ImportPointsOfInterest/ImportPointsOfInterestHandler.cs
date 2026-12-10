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
            // The replacement and the measuring of every offer happen under the derived data's lock: a collecting run that
            // ends meanwhile waits instead of saving nearest points that are being replaced.
            var replaced = new PointOfInterestReplaceResult(0, 0);
            DerivedDataResult? derived;
            try
            {
                derived = await derivedData.ReplaceAndRecalculateAsync(
                    async token =>
                    {
                        replaced = await repository.ReplaceAsync(
                            extract.ReadAsync(token), settings.MinPointsOfInterest, settings.SimplifyToleranceM, token);
                        return replaced.StoredCount >= settings.MinPointsOfInterest;
                    },
                    cancellationToken);
            }
            catch (PointOfInterestReadException e)
            {
                return new ImportPointsOfInterestOutcome(null, e.Failure);
            }

            if (derived is null)
            {
                return new ImportPointsOfInterestOutcome(null, new Failure(
                    Incomplete,
                    $"The extract gave {replaced.StoredCount} points of interest, fewer than {settings.MinPointsOfInterest}",
                    FailureKind.Failed));
            }

            return new ImportPointsOfInterestOutcome(
                new ImportPointsOfInterestResult(
                    false, replaced.StoredCount, extract.SkippedCount + replaced.SkippedCount, derived.Surroundings.OfferCount),
                null);
        }
    }
}
