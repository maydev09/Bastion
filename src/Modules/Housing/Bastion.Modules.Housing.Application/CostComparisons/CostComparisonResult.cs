namespace Bastion.Modules.Housing.Application.CostComparisons;

// The offers that could be compared (listed, counted by the statistics, with rooms, an area, a point and a monthly cost),
// those that got a comparison, those of them whose score is approximate (few comparables), and those left without one
// because their cost is incomplete.
public sealed record CostComparisonResult(int CheckedCount, int ComparedCount, int ApproximateCount, int IncompleteCount);
