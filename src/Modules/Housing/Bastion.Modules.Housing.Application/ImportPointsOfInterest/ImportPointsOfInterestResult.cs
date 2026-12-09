namespace Bastion.Modules.Housing.Application.ImportPointsOfInterest;

// IsUpToDate: a scheduled run found the newest import recent enough and imported nothing.
public sealed record ImportPointsOfInterestResult(bool IsUpToDate, int PointOfInterestCount, int SkippedCount, int MeasuredOfferCount);
