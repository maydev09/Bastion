namespace Bastion.Modules.Housing.Application.Abstractions;

// Reading an extract broke off midway (the reading tool failed); the import keeps the stored points of interest.
public sealed class PointOfInterestReadException(Failure failure) : Exception(failure.Detail)
{
    public Failure Failure { get; } = failure;
}
