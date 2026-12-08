namespace Bastion.Modules.Housing.Domain;

// Table housing.cost_comparison: the offer's monthly cost next to what it is expected to cost (ExpectedTotal, in Currency: the
// pricing model for its attributes and location, moved by its comparables, ComparableOfferIds, the nearest first);
// DifferencePercent how far the offer's own monthly cost lies above (+) or below (−) it, and Score its place among the
// compared flats by expected / own cost (0 to 100, 50 typical, more is better value). CheaperComparableCount of the
// comparables cost less per m², EstimatedRentCount of them have an estimated rent, and the farthest one lies FarthestKm away.
public sealed record CostComparison(
    int OfferId,
    decimal ExpectedTotal,
    Currency Currency,
    decimal DifferencePercent,
    int Score,
    IReadOnlyList<int> ComparableOfferIds,
    int CheaperComparableCount,
    int EstimatedRentCount,
    decimal FarthestKm,
    DateTimeOffset CalculatedAt);
