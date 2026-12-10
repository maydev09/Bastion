using Bastion.BuildingBlocks.Jobs;
using Bastion.Modules.Housing.Application.ImportPointsOfInterest;

namespace Bastion.Modules.Housing.Infrastructure.Jobs;

// Scheduled daily, but imports only when the newest import is older than MaxAgeDays (a schedule "every 3 months" would
// start again with every deploy); started by hand it always imports.
public sealed class ImportPointsOfInterestJob(ImportPointsOfInterestHandler handler) : IJob
{
    public const string Name = "ImportPointsOfInterest";

    public async Task<JobSummary> Run(JobContext context, CancellationToken cancellationToken)
    {
        var outcome = await handler.Handle(onlyWhenOld: context.Trigger == JobTrigger.Schedule, cancellationToken);
        if (outcome.Failure is { } failure)
        {
            throw new JobFailedException(failure.Code, failure.Detail);
        }

        var result = outcome.Result!;
        return new JobSummary(result.IsUpToDate
            ? new Dictionary<string, long> { ["upToDate"] = 1 }
            : new Dictionary<string, long>
            {
                ["pointsOfInterest"] = result.PointOfInterestCount,
                ["skipped"] = result.SkippedCount,
                ["measuredOffers"] = result.MeasuredOfferCount,
            });
    }
}
