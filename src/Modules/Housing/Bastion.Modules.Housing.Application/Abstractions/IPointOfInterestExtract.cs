using Bastion.Modules.Housing.Domain;

namespace Bastion.Modules.Housing.Application.Abstractions;

// A downloaded extract ready to be read once, point by point, so no list of all of them is ever held in memory.
// Disposing it deletes its files.
public interface IPointOfInterestExtract : IAsyncDisposable
{
    // Throws PointOfInterestReadException when reading breaks off; the points read so far must not be used.
    IAsyncEnumerable<ParsedPointOfInterest> ReadAsync(CancellationToken cancellationToken);

    // Objects of our categories that could not be read (no geometry, an odd value); known once ReadAsync has ended.
    int SkippedCount { get; }
}
