using Bastion.Modules.Housing.Domain;

namespace Bastion.Modules.Housing.Application.ListOffers;

// The offer's monthly cost against its comparables: the nearest offers the statistics count (ComparableCount, at most
// CostComparisonOptions.Comparables, all within FarthestKm) with the same rooms (4 and more together) and an area at most
// CostComparisonOptions.MaxAreaRatio times larger or smaller; each flat counts once. TypicalTotal is their median monthly cost
// per m² times the offer's area, in Currency; DifferencePercent is the offer's monthly cost against it (−14.2: 14.2% cheaper).
// CheaperComparableCount of the comparables cost less per m²; EstimatedRentCount of them have an estimated rent, so their
// monthly cost is an estimate too. These are asking prices, not what flats rent for. Calculated for every listed offer the
// statistics count at the end of every collecting run; null when the offer has fewer than CostComparisonOptions.MinComparables.
public sealed record CostComparisonItem
{
    public required decimal TypicalTotal { get; init; }

    public required Currency Currency { get; init; }

    public required decimal DifferencePercent { get; init; }

    public required int ComparableCount { get; init; }

    public required int CheaperComparableCount { get; init; }

    public required int EstimatedRentCount { get; init; }

    public required decimal FarthestKm { get; init; }

    // When the comparison got its current values; an older time means it has not changed since.
    public required DateTimeOffset CalculatedAt { get; init; }
}
