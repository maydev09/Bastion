namespace Bastion.Modules.Housing.Application.CostComparisons;

// The offers that could be compared (listed, counted by the statistics, with rooms, an area, a point and a monthly cost) and
// those that got a comparison (enough comparables).
public sealed record CostComparisonResult(int CheckedCount, int ComparedCount);
