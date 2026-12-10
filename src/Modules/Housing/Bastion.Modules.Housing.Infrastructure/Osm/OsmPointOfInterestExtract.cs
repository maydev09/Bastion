using System.Runtime.CompilerServices;
using System.Text.Json;
using Bastion.Modules.Housing.Application.Abstractions;
using Bastion.Modules.Housing.Domain;
using Microsoft.Extensions.Logging;

namespace Bastion.Modules.Housing.Infrastructure.Osm;

// The extract cut to our categories, read once: osmium exports it as GeoJSON one object a line and each line becomes a
// point of interest as it comes. Disposing it deletes the cut file, and the downloaded extract unless it is kept.
public sealed partial class OsmPointOfInterestExtract(
    Osmium osmium, string extract, string filtered, bool keepExtract, double minForestHectares, ILogger logger)
    : IPointOfInterestExtract
{
    public int SkippedCount { get; private set; }

    // An object that cannot be read is skipped and logged; osmium failing midway ends the reading.
    public async IAsyncEnumerable<ParsedPointOfInterest> ReadAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        string[] export = ["export", filtered, "-f", "geojsonseq", "--geometry-types=point,polygon", "-a", "type,id", "-o", "-"];
        await using var lines = osmium.ReadLinesAsync(export, cancellationToken).GetAsyncEnumerator(cancellationToken);
        while (await MoveNextAsync(lines))
        {
            if (ReadPoint(lines.Current) is { } point)
            {
                yield return point;
            }
        }
    }

    public ValueTask DisposeAsync()
    {
        File.Delete(filtered);
        if (!keepExtract)
        {
            File.Delete(extract);
        }

        return ValueTask.CompletedTask;
    }

    // C# allows no yield inside a try with a catch, so the failure of the next line is caught here.
    private static async Task<bool> MoveNextAsync(IAsyncEnumerator<string> lines)
    {
        try
        {
            return await lines.MoveNextAsync();
        }
        catch (OsmiumException e)
        {
            throw new PointOfInterestReadException(new Failure(OsmPointOfInterestSource.Failed, e.Message, FailureKind.Failed));
        }
    }

    private ParsedPointOfInterest? ReadPoint(string line)
    {
        try
        {
            return OsmPointsOfInterest.Read(line, minForestHectares);
        }
        catch (Exception e) when (e is JsonException or FormatException or KeyNotFoundException or InvalidOperationException)
        {
            SkippedCount++;
            LogSkipped(logger, e, line.Length > 200 ? line[..200] : line);
            return null;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "An OpenStreetMap object could not be read and was skipped: {Line}")]
    private static partial void LogSkipped(ILogger logger, Exception exception, string line);
}
