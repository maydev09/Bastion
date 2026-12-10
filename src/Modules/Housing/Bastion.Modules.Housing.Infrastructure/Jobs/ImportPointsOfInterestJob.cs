using Bastion.BuildingBlocks.Jobs;
using Bastion.Modules.Housing.Application.ImportPointsOfInterest;

namespace Bastion.Modules.Housing.Infrastructure.Jobs;

// Scheduled once a quarter at night (Every, counted from the last run, so a run started by hand starts the quarter anew).
public sealed class ImportPointsOfInterestJob(ImportPointsOfInterestHandler handler) : IJob
{
    public const string Name = "ImportPointsOfInterest";

    public async Task<JobSummary> Run(JobContext context, CancellationToken cancellationToken)
    {
        var outcome = await handler.Handle(cancellationToken);
        if (outcome.Failure is { } failure)
        {
            throw new JobFailedException(failure.Code, failure.Detail);
        }

        var result = outcome.Result!;
        return new JobSummary(new Dictionary<string, long>
        {
            ["pointsOfInterest"] = result.PointOfInterestCount,
            ["skipped"] = result.SkippedCount,
            ["measuredOffers"] = result.MeasuredOfferCount,
        });
    }
}
