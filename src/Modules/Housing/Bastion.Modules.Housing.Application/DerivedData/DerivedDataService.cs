using Bastion.Modules.Housing.Application.CostComparisons;
using Bastion.Modules.Housing.Application.MonthlyCosts;
using Bastion.Modules.Housing.Application.OfferDuplicates;
using Bastion.Modules.Housing.Application.StatisticsExclusions;
using Bastion.Modules.Housing.Application.Surroundings;

namespace Bastion.Modules.Housing.Application.DerivedData;

// What Bastion calculates for the offers from their own data and from the market: the group statistics (rent rates, price
// fences), and with them the monthly cost of every offer and whether the statistics leave it out, which offers list a
// flat an earlier offer already lists, how each offer's monthly cost compares with similar offers nearby (it needs the
// other three), and the nearest points of interest of every offer (its surroundings). The collecting jobs
// call it as their last step, so the data is complete when a run ends; it takes a few seconds for all listed offers.
// One calculation at a time (a registered singleton): two runs ending together never write over each other.
public sealed class DerivedDataService(
    MonthlyCostService costs,
    StatisticsExclusionService exclusions,
    OfferDuplicateService duplicates,
    CostComparisonService comparisons,
    SurroundingsService surroundings)
    : IDisposable
{
    private readonly SemaphoreSlim _lock = new(1, 1);

    public async Task<DerivedDataResult> RecalculateAllAsync(CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken);
        try
        {
            return new(
                await costs.RecalculateAllAsync(cancellationToken),
                await exclusions.RecalculateAllAsync(cancellationToken),
                await duplicates.RecalculateAllAsync(cancellationToken),
                await comparisons.RecalculateAllAsync(cancellationToken),
                await surroundings.RecalculateAllAsync(cancellationToken));
        }
        finally
        {
            _lock.Release();
        }
    }

    public void Dispose() => _lock.Dispose();
}
