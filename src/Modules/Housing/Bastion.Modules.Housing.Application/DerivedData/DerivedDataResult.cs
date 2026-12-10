using Bastion.Modules.Housing.Application.CostComparisons;
using Bastion.Modules.Housing.Application.MonthlyCosts;
using Bastion.Modules.Housing.Application.OfferDuplicates;
using Bastion.Modules.Housing.Application.StatisticsExclusions;
using Bastion.Modules.Housing.Application.Surroundings;

namespace Bastion.Modules.Housing.Application.DerivedData;

public sealed record DerivedDataResult(
    MonthlyCostResult Costs,
    StatisticsExclusionResult Exclusions,
    OfferDuplicateResult Duplicates,
    CostComparisonResult Comparisons,
    SurroundingsResult Surroundings);
