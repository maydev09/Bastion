namespace Bastion.Modules.Housing.Application.Abstractions;

// Extract: ready to be read; null when the download or the preparation failed.
public sealed record PointOfInterestFetchResult(IPointOfInterestExtract? Extract, Failure? Failure = null)
{
    public static PointOfInterestFetchResult Failed(Failure failure) => new(null, failure);
}
