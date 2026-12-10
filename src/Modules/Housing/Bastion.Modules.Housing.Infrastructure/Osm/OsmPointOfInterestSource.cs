using System.Diagnostics;
using Bastion.Modules.Housing.Application.Abstractions;
using Bastion.Modules.Housing.Application.ImportPointsOfInterest;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Bastion.Modules.Housing.Infrastructure.Osm;

// The points of interest of Poland from the OpenStreetMap extract (Geofabrik, about 2 GB, updated daily): the extract is
// downloaded, osmium keeps only the objects our categories may come from (about 200 MB) and exports them as GeoJSON, one
// object a line (about 1 GB, read as it comes, never stored; see OsmPointOfInterestExtract). Both files are deleted
// afterwards unless KeepExtract.
// Geofabrik is a download service, not a scraped portal, so no robots.txt rules apply.
public sealed partial class OsmPointOfInterestSource(
    HttpClient http,
    IOptions<ImportPointsOfInterestOptions> options,
    IHostEnvironment environment,
    ILogger<OsmPointOfInterestSource> logger) : IPointOfInterestSource
{
    public const string Unavailable = "housing.pointsOfInterestUnavailable";
    public const string Failed = "housing.pointsOfInterestFailed";

    private const string FilteredFileName = "points-of-interest.osm.pbf";

    // Downloads the extract and cuts it to our categories; the points are read from the returned extract.
    public async Task<PointOfInterestFetchResult> FetchAsync(CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var directory = Path.Combine(environment.ContentRootPath, settings.Directory);
        Directory.CreateDirectory(directory);
        var extract = Path.Combine(directory, Path.GetFileName(settings.ExtractUrl.AbsolutePath));
        var filtered = Path.Combine(directory, FilteredFileName);
        // A command with a path (scripts/osmium.sh) is relative to the content root, like the directory.
        var command = settings.Osmium.Contains('/') ? Path.Combine(environment.ContentRootPath, settings.Osmium) : settings.Osmium;
        var osmium = new Osmium(command, directory);
        var files = new OsmPointOfInterestExtract(osmium, extract, filtered, settings.KeepExtract, settings.MinForestHectares, logger);
        try
        {
            var started = Stopwatch.GetTimestamp();
            if (!(settings.KeepExtract && File.Exists(extract)))
            {
                if (await DownloadAsync(extract, cancellationToken) is { } failure)
                {
                    await files.DisposeAsync();
                    return PointOfInterestFetchResult.Failed(failure);
                }

                var downloadSeconds = SecondsSince(started);
                var downloadMb = SizeMb(extract);
                LogDownloaded(logger, settings.ExtractUrl, downloadMb, downloadSeconds);
            }

            started = Stopwatch.GetTimestamp();
            await osmium.RunAsync(["tags-filter", extract, .. OsmPointsOfInterest.FilterExpressions, "--overwrite", "-o", filtered], cancellationToken);
            var filterSeconds = SecondsSince(started);
            var filteredMb = SizeMb(filtered);
            LogFiltered(logger, filteredMb, filterSeconds);
            return new PointOfInterestFetchResult(files);
        }
        catch (OsmiumException e)
        {
            await files.DisposeAsync();
            return PointOfInterestFetchResult.Failed(new Failure(Failed, e.Message, FailureKind.Failed));
        }
    }

    // Into a .part file first, so a broken download never looks like an extract.
    private async Task<Failure?> DownloadAsync(string extract, CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var part = extract + ".part";
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(settings.DownloadTimeoutMinutes));
        try
        {
            using var response = await http.GetAsync(settings.ExtractUrl, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (!response.IsSuccessStatusCode)
            {
                return new Failure(Unavailable, $"{settings.ExtractUrl} answered {(int)response.StatusCode}", FailureKind.Unavailable);
            }

            await using (var file = File.Create(part))
            {
                await response.Content.CopyToAsync(file, timeout.Token);
            }

            File.Move(part, extract, overwrite: true);
            return null;
        }
        catch (HttpRequestException e)
        {
            return new Failure(Unavailable, $"{settings.ExtractUrl} could not be downloaded: {e.Message}", FailureKind.Unavailable);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new Failure(Unavailable, $"{settings.ExtractUrl} took longer than {settings.DownloadTimeoutMinutes} minutes", FailureKind.Unavailable);
        }
        finally
        {
            File.Delete(part);
        }
    }

    private static int SecondsSince(long started) => (int)Stopwatch.GetElapsedTime(started).TotalSeconds;

    private static long SizeMb(string path) => new FileInfo(path).Length / 1_000_000;

    [LoggerMessage(Level = LogLevel.Information, Message = "Points of interest: downloaded {Url} ({SizeMb} MB) in {Seconds} s")]
    private static partial void LogDownloaded(ILogger logger, Uri url, long sizeMb, int seconds);

    [LoggerMessage(Level = LogLevel.Information, Message = "Points of interest: osmium cut the extract to our categories ({SizeMb} MB) in {Seconds} s")]
    private static partial void LogFiltered(ILogger logger, long sizeMb, int seconds);
}
