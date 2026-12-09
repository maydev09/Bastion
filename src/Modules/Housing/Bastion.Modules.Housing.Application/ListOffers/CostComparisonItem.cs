using Bastion.Modules.Housing.Application.CostComparisons;
using Bastion.Modules.Housing.Domain;

namespace Bastion.Modules.Housing.Application.ListOffers;

// The offer's monthly cost against what it is expected to cost, and its value for money. ExpectedTotal is the expected
// monthly cost in Currency: the pricing model's for the offer's attributes and location (PricingModel), moved by how far its
// comparables lie from their own expected costs. The comparables are the nearest offers the statistics count (ComparableCount,
// at most CostComparisonOptions.Comparables, all within FarthestKm) with the same rooms (4 and more together) and an area at
// most CostComparisonOptions.MaxAreaRatio times larger or smaller; each flat counts once. DifferencePercent is the offer's
// monthly cost against ExpectedTotal (−14.2: 14.2% cheaper); Score its place among the compared flats (each by its newest listing) by expected / own cost,
// 0 to 100 (50 typical, 81 and more the best fifth), pulled toward 50 the fewer comparables the offer has; below
// CostComparisonService.ReliableComparables it is approximate (IsApproximate). CheaperComparableCount of the comparables cost
// less per m²; EstimatedRentCount of them have an estimated rent, so their monthly cost is an estimate too. These are asking
// prices, not what flats rent for. Calculated for every listed offer the statistics count and whose monthly cost is not
// incomplete, at the end of every collecting run.
public sealed record CostComparisonItem
{
    public required decimal ExpectedTotal { get; init; }

    public required Currency Currency { get; init; }

    public required decimal DifferencePercent { get; init; }

    public required int Score { get; init; }

    public required int ComparableCount { get; init; }

    public required int CheaperComparableCount { get; init; }

    public required int EstimatedRentCount { get; init; }

    // 0 without comparables.
    public required decimal FarthestKm { get; init; }

    public bool IsApproximate => ComparableCount < CostComparisonService.ReliableComparables;

    // When the comparison got its current values; an older time means it has not changed since.
    public required DateTimeOffset CalculatedAt { get; init; }
}
