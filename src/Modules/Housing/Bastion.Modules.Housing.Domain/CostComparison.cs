namespace Bastion.Modules.Housing.Domain;

// Table housing.cost_comparison: the offer's monthly cost next to what similar offers nearby cost (ComparableOfferIds, the
// nearest first). TypicalTotal is their median monthly cost per m² times the offer's area, in Currency; DifferencePercent how
// far the offer's own monthly cost lies above (+) or below (−) it. CheaperComparableCount of the comparables cost less per m²,
// EstimatedRentCount of them have an estimated rent, and the farthest one lies FarthestKm away.
public sealed record CostComparison(
    int OfferId,
    decimal TypicalTotal,
    Currency Currency,
    decimal DifferencePercent,
    IReadOnlyList<int> ComparableOfferIds,
    int CheaperComparableCount,
    int EstimatedRentCount,
    decimal FarthestKm,
    DateTimeOffset CalculatedAt);
