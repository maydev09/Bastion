using System.Diagnostics;
using Bastion.BuildingBlocks.Jobs;
using Bastion.Modules.Housing.Application.Abstractions;
using Bastion.Modules.Housing.Domain;
using Bastion.Modules.Housing.Infrastructure.Jobs;
using Dapper;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Bastion.Modules.Housing.Infrastructure.Repositories;

// PostGIS does the geometry (ADR 0022): points of interest are stored in metres (EPSG:2180), offers' points come in as
// longitude and latitude (EPSG:4326) and the nearest point goes back in them.
public sealed partial class PointOfInterestRepository(NpgsqlDataSource db, ILogger<PointOfInterestRepository> logger)
    : IPointOfInterestRepository
{
    // Rows per INSERT: big enough to be quick, small enough for one statement.
    private const int InsertBatchSize = 5_000;

    // Replacing some 650 000 rows (and the offers' nearest ones with them) takes longer than a command's default 30 s.
    private const int PublishTimeoutSeconds = 30 * 60;

    // An import loads into this temporary table first, already in metres and simplified (outlines; a point stays as it
    // is), and replaces the stored points only once all of them have come and there are enough. Only this transaction
    // sees it, and it is dropped with the transaction.
    private const string CreateStagingSql = """
        CREATE TEMPORARY TABLE point_of_interest_staging (
            category integer NOT NULL,
            name text,
            osm_element text NOT NULL,
            geom geometry(Geometry, 2180) NOT NULL
        ) ON COMMIT DROP
        """;

    // A shape the database cannot read comes back NULL from read_point_of_interest_geom and is left out.
    private const string InsertStagingSql = """
        INSERT INTO point_of_interest_staging (category, name, osm_element, geom)
        SELECT r.category, r.name, r.osm_element, r.geom
        FROM (
            SELECT u.category, u.name, u.osm_element, housing.read_point_of_interest_geom(u.geojson, @ToleranceM) AS geom
            FROM unnest(@Categories, @Names, @OsmElements, @GeoJsons) AS u (category, name, osm_element, geojson)
        ) r
        WHERE r.geom IS NOT NULL
        """;

    // The offers' nearest points of interest go with the old ones (ON DELETE CASCADE); the job measures them again at once.
    private const string PublishSql = """
        DELETE FROM housing.point_of_interest;
        INSERT INTO housing.point_of_interest (category, name, osm_element, geom)
        SELECT category, name, osm_element, geom FROM point_of_interest_staging;
        """;

    // An offer with nothing of any category within the search radius has no rows either, so it is measured on every run;
    // that takes milliseconds and hardly happens in Poland.
    private const string UnmeasuredOfferPointsSql = """
        SELECT o.id AS offer_id, o.latitude, o.longitude
        FROM housing.offer o
        WHERE o.removed_at IS NULL AND o.latitude IS NOT NULL AND o.longitude IS NOT NULL
          AND NOT EXISTS (SELECT 1 FROM housing.offer_point_of_interest p WHERE p.offer_id = o.id)
          AND EXISTS (SELECT 1 FROM housing.point_of_interest)
        """;

    // For every offer and category the nearest one by the GiST index (geom <-> point walks the index nearest first, so
    // LIMIT 1 reads a few rows, not the whole category), then its exact distance and nearest point.
    private const string FindNearestSql = """
        SELECT o.offer_id, c.category, n.id AS point_of_interest_id, round(n.distance_m)::integer AS distance_m,
            ST_Y(n.nearest) AS latitude, ST_X(n.nearest) AS longitude
        FROM unnest(@OfferIds, @Latitudes, @Longitudes) AS o (offer_id, latitude, longitude)
        CROSS JOIN LATERAL (SELECT ST_Transform(ST_SetSRID(ST_MakePoint(o.longitude, o.latitude), 4326), 2180) AS point) p
        CROSS JOIN unnest(@Categories) AS c (category)
        CROSS JOIN LATERAL (
            SELECT i.id, ST_Distance(i.geom, p.point) AS distance_m,
                ST_Transform(ST_ClosestPoint(i.geom, p.point), 4326) AS nearest
            FROM housing.point_of_interest i
            WHERE i.category = c.category
            ORDER BY i.geom <-> p.point
            LIMIT 1) n
        WHERE n.distance_m <= @MaxDistanceM
        """;

    // Another job may move an offer (which clears its surroundings) or an import replace the points of interest while
    // the offers are measured: such an offer, or a deleted one, gets no row and is measured again next time.
    private const string SaveNearestSql = """
        INSERT INTO housing.offer_point_of_interest (offer_id, category, point_of_interest_id, distance_m, latitude, longitude)
        SELECT u.offer_id, u.category, u.point_of_interest_id, u.distance_m, u.latitude, u.longitude
        FROM unnest(@NearestOfferIds, @Categories, @PointOfInterestIds, @DistancesM, @Latitudes, @Longitudes)
            AS u (offer_id, category, point_of_interest_id, distance_m, latitude, longitude)
        JOIN unnest(@OfferIds, @OfferLatitudes, @OfferLongitudes) AS m (offer_id, latitude, longitude) ON m.offer_id = u.offer_id
        JOIN housing.offer o ON o.id = m.offer_id AND o.latitude = m.latitude AND o.longitude = m.longitude
        WHERE EXISTS (SELECT 1 FROM housing.point_of_interest i WHERE i.id = u.point_of_interest_id)
        ON CONFLICT (offer_id, category) DO NOTHING
        """;

    private static readonly int[] Categories = Enum.GetValues<PointOfInterestCategory>().Select(c => (int)c).ToArray();

    public async Task<PointOfInterestReplaceResult> ReplaceAsync(
        IAsyncEnumerable<ParsedPointOfInterest> points, int minCount, double simplifyToleranceM, CancellationToken cancellationToken)
    {
        await using var connection = await db.OpenConnectionAsync(cancellationToken);
        // Without a commit, disposing the transaction rolls it back: too few points, or reading broke off, change nothing.
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(CreateStagingSql, transaction: transaction, cancellationToken: cancellationToken));
        var started = Stopwatch.GetTimestamp();

        var read = 0;
        var stored = 0;
        var batch = new List<ParsedPointOfInterest>(InsertBatchSize);
        await foreach (var point in points.WithCancellation(cancellationToken))
        {
            batch.Add(point);
            read++;
            if (batch.Count == InsertBatchSize)
            {
                stored += await InsertStagingAsync(connection, transaction, batch, simplifyToleranceM, cancellationToken);
                batch.Clear();
            }
        }

        stored += await InsertStagingAsync(connection, transaction, batch, simplifyToleranceM, cancellationToken);
        var result = new PointOfInterestReplaceResult(stored, read - stored);
        var loadSeconds = SecondsSince(started);
        LogLoaded(logger, result.StoredCount, result.SkippedCount, loadSeconds);
        if (stored < minCount)
        {
            LogTooFew(logger, stored, minCount);
            return result;
        }

        started = Stopwatch.GetTimestamp();
        await connection.ExecuteAsync(new CommandDefinition(
            PublishSql, transaction: transaction, commandTimeout: PublishTimeoutSeconds, cancellationToken: cancellationToken));
        await transaction.CommitAsync(cancellationToken);
        var replaceSeconds = SecondsSince(started);
        LogReplaced(logger, replaceSeconds);
        return result;
    }

    public async Task<IReadOnlyList<OfferPoint>> ListUnmeasuredOfferPointsAsync(CancellationToken cancellationToken)
    {
        await using var connection = await db.OpenConnectionAsync(cancellationToken);
        var rows = await connection.QueryAsync<(int OfferId, decimal Latitude, decimal Longitude)>(
            new CommandDefinition(UnmeasuredOfferPointsSql, cancellationToken: cancellationToken));
        return rows.Select(r => new OfferPoint(r.OfferId, r.Latitude, r.Longitude)).ToList();
    }

    public async Task<IReadOnlyList<OfferPointOfInterest>> FindNearestAsync(
        IReadOnlyList<OfferPoint> offers, double maxDistanceM, CancellationToken cancellationToken)
    {
        await using var connection = await db.OpenConnectionAsync(cancellationToken);
        var rows = await connection.QueryAsync<(int OfferId, int Category, int PointOfInterestId, int DistanceM, double Latitude, double Longitude)>(
            new CommandDefinition(FindNearestSql, new
            {
                OfferIds = offers.Select(o => o.OfferId).ToArray(),
                Latitudes = offers.Select(o => o.Latitude).ToArray(),
                Longitudes = offers.Select(o => o.Longitude).ToArray(),
                Categories,
                MaxDistanceM = maxDistanceM,
            }, cancellationToken: cancellationToken));
        return rows.Select(r => new OfferPointOfInterest(
            r.OfferId, (PointOfInterestCategory)r.Category, r.PointOfInterestId, r.DistanceM, r.Latitude, r.Longitude)).ToList();
    }

    public async Task SaveNearestAsync(
        IReadOnlyList<OfferPoint> offers, IReadOnlyList<OfferPointOfInterest> nearest, CancellationToken cancellationToken)
    {
        await using var connection = await db.OpenConnectionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(SaveNearestSql, new
        {
            OfferIds = offers.Select(o => o.OfferId).ToArray(),
            OfferLatitudes = offers.Select(o => o.Latitude).ToArray(),
            OfferLongitudes = offers.Select(o => o.Longitude).ToArray(),
            NearestOfferIds = nearest.Select(n => n.OfferId).ToArray(),
            Categories = nearest.Select(n => (int)n.Category).ToArray(),
            PointOfInterestIds = nearest.Select(n => n.PointOfInterestId).ToArray(),
            DistancesM = nearest.Select(n => n.DistanceM).ToArray(),
            Latitudes = nearest.Select(n => n.Latitude).ToArray(),
            Longitudes = nearest.Select(n => n.Longitude).ToArray(),
        }, cancellationToken: cancellationToken));
    }

    // Returns how many of the batch were stored (the rest had a shape the database could not read).
    private static async Task<int> InsertStagingAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        List<ParsedPointOfInterest> batch,
        double simplifyToleranceM,
        CancellationToken cancellationToken)
    {
        if (batch.Count == 0)
        {
            return 0;
        }

        return await connection.ExecuteAsync(new CommandDefinition(InsertStagingSql, new
        {
            ToleranceM = simplifyToleranceM,
            Categories = batch.Select(p => (int)p.Category).ToArray(),
            Names = batch.Select(p => p.Name).ToArray(),
            OsmElements = batch.Select(p => p.OsmElement).ToArray(),
            GeoJsons = batch.Select(p => p.GeoJson).ToArray(),
        }, transaction, cancellationToken: cancellationToken));
    }

    private static int SecondsSince(long started) => (int)Stopwatch.GetElapsedTime(started).TotalSeconds;

    // Loading reads osmium's export as it comes, so its time includes the export.
    [LoggerMessage(Level = LogLevel.Information, Message = "Points of interest: loaded {Stored} ({Skipped} with a shape the database could not read) in {Seconds} s")]
    private static partial void LogLoaded(ILogger logger, int stored, int skipped, int seconds);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Points of interest: only {Stored} loaded, fewer than {MinCount}; the stored ones are kept")]
    private static partial void LogTooFew(ILogger logger, int stored, int minCount);

    [LoggerMessage(Level = LogLevel.Information, Message = "Points of interest: replaced the stored ones in {Seconds} s; the offers are measured next")]
    private static partial void LogReplaced(ILogger logger, int seconds);
}
