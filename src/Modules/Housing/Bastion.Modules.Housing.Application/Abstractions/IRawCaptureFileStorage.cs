using Bastion.Modules.Housing.Domain;

namespace Bastion.Modules.Housing.Application.Abstractions;

public interface IRawCaptureFileStorage
{
    Task WriteAsync(RawCapture capture, byte[] content, CancellationToken cancellationToken);

    // Null when the file is missing or cannot be decompressed (damaged).
    Task<byte[]?> ReadAsync(RawCapture capture, CancellationToken cancellationToken);

    // Returns the size of the deleted files in bytes.
    long DeleteDaysBefore(DateOnly day);
}
