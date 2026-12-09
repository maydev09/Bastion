namespace Bastion.Modules.Housing.Application.Abstractions;

public interface IPointOfInterestSource
{
    Task<PointOfInterestFetchResult> FetchAsync(CancellationToken cancellationToken);
}
