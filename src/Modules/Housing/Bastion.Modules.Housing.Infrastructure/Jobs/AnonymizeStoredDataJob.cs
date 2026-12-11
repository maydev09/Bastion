using Bastion.BuildingBlocks.Jobs;
using Bastion.Modules.Housing.Application.AnonymizeStoredData;

namespace Bastion.Modules.Housing.Infrastructure.Jobs;

// Started by hand after the anonymization rules learned something new.
public sealed class AnonymizeStoredDataJob(AnonymizeStoredDataHandler handler) : IJob
{
    public const string Name = "AnonymizeStoredData";

    public async Task<JobSummary> Run(JobContext context, CancellationToken cancellationToken)
    {
        var result = await handler.Handle(cancellationToken);
        return new JobSummary(new Dictionary<string, long>
        {
            ["pages"] = result.PageCount,
            ["anonymizedPages"] = result.AnonymizedPageCount,
            ["failedPages"] = result.FailedPageCount,
            ["anonymizedOffers"] = result.AnonymizedOfferCount,
            ["anonymizedChanges"] = result.AnonymizedChangeCount,
        });
    }
}
