namespace Bastion.Modules.Housing.Application.Abstractions;

// StoredCount: the points of interest loaded (and stored, when there were enough); SkippedCount: those whose shape the
// database could not read, left out.
public sealed record PointOfInterestReplaceResult(int StoredCount, int SkippedCount);
