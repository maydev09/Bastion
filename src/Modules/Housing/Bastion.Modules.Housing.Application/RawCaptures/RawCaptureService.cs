using System.Security.Cryptography;
using Bastion.Modules.Housing.Application.Abstractions;
using Bastion.Modules.Housing.Domain;
using Microsoft.Extensions.Options;

namespace Bastion.Modules.Housing.Application.RawCaptures;

public sealed class RawCaptureService(
    IRawCaptureRepository repository,
    IRawCaptureFileStorage files,
    TimeProvider time,
    IOptions<RawCaptureRetentionOptions> retention)
{
    public async Task<RawCapture> SaveAsync(Source source, RawPage page, CancellationToken cancellationToken)
    {
        var capture = new RawCapture(
            0,
            source,
            page.Kind,
            page.ContentType,
            page.Url,
            page.HttpStatus,
            time.GetUtcNow(),
            page.Content.Length,
            Convert.ToHexStringLower(SHA256.HashData(page.Content)));
        capture = capture with { Id = await repository.AddAsync(capture, cancellationToken) };
        await files.WriteAsync(capture, page.Content, cancellationToken);
        return capture;
    }

    public Task<IReadOnlyList<RawCapture>> ListAsync(CancellationToken cancellationToken) =>
        repository.ListAsync(cancellationToken);

    public async Task<RawPage?> ReadAsync(RawCapture capture, CancellationToken cancellationToken)
    {
        var content = await files.ReadAsync(capture, cancellationToken);
        return content is null
            ? null
            : new RawPage(capture.Url, capture.Kind, capture.ContentType, capture.HttpStatus, content);
    }

    // Stores the page again, e.g. masked by newer anonymization rules.
    public async Task ReplaceAsync(RawCapture capture, byte[] content, CancellationToken cancellationToken)
    {
        await files.WriteAsync(capture, content, cancellationToken);
        // Not canceled once the file is replaced: the row must describe the file on disk.
        await repository.UpdateContentAsync(capture.Id, content.Length, Convert.ToHexStringLower(SHA256.HashData(content)), CancellationToken.None);
    }

    public async Task<RetentionResult> DeleteExpiredAsync(CancellationToken cancellationToken)
    {
        var firstKeptDay = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime).AddDays(-retention.Value.RetentionDays);
        var start = new DateTimeOffset(firstKeptDay.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

        var deleted = await repository.DeleteFetchedBeforeAsync(start, cancellationToken);
        var freedBytes = files.DeleteDaysBefore(firstKeptDay);
        return new RetentionResult(deleted, freedBytes);
    }
}
