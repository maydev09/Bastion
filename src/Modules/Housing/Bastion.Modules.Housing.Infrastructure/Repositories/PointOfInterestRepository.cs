using Bastion.BuildingBlocks.Jobs;
using Bastion.Modules.Housing.Application.Abstractions;
using Bastion.Modules.Housing.Domain;
using Bastion.Modules.Housing.Infrastructure.Jobs;
using Dapper;
using Npgsql;

namespace Bastion.Modules.Housing.Infrastructure.Repositories;

// PostGIS does the geometry (ADR 0022): points of interest are stored in metres (EPSG:2180), offers' points come in as
// longitude and latitude (EPSG:4326) and the nearest point goes back in them.
public sealed class PointOfInterestRepository(NpgsqlDataSource db) : IPointOfInterestRepository
{
    // Rows per INSERT and offers per nearest search: big enough to be quick, small enough for one statement.
    private const int InsertBatchSize = 5_000;
    private const int SearchBatchSize = 500;

    // Replacing some 650 000 rows (and the offers' nearest ones with them) takes longer than a command's default 30 s.
    private const int PublishTimeoutSeconds = 30 * 60;

    // A run that found the data recent enough imported nothing, and says so with "upToDate" instead of the counts.
    private const string LastImportedAtSql = """
        SELECT max(finished_at)
        FROM housing.job_run
        WHERE job = @Job AND status = @Succeeded AND summary->>'pointsOfInterest' IS NOT NULL
        """;

    private const string NewestIdSql = "SELECT max(id) FROM housing.point_of_interest";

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

    private const string InsertStagingSql = """
        INSERT INTO point_of_interest_staging (category, name, osm_element, geom)
        SELECT u.category, u.name, u.osm_element,
            ST_SimplifyPreserveTopology(ST_Transform(ST_SetSRID(ST_GeomFromGeoJSON(u.geojson), 4326), 2180), @ToleranceM)
        FROM unnest(@Categories, @Names, @OsmElements, @GeoJsons) AS u (category, name, osm_element, geojson)
        """;

    // The offers' nearest points of interest go with the old ones (ON DELETE CASCADE); the job measures them again at once.
    private const string PublishSql = """
        DELETE FROM housing.point_of_interest;
        INSERT INTO housing.point_of_interest (category, name, osm_element, geom)
        SELECT category, name, osm_element, geom FROM point_of_interest_staging;
        """;

    private const string OfferPointsSql = """
        SELECT id AS offer_id, latitude, longitude
        FROM housing.offer
        WHERE removed_at IS NULL AND latitude IS NOT NULL AND longitude IS NOT NULL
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

    private const string SaveNearestSql = """
        DELETE FROM housing.offer_point_of_interest p
        WHERE p.offer_id = ANY(@OfferIds)
          AND NOT EXISTS (SELECT 1 FROM unnest(@NearestOfferIds, @Categories) AS u (offer_id, category)
                          WHERE u.offer_id = p.offer_id AND u.category = p.category);
        INSERT INTO housing.offer_point_of_interest AS p (offer_id, category, point_of_interest_id, distance_m, latitude, longitude)
        SELECT u.*
        FROM unnest(@NearestOfferIds, @Categories, @PointOfInterestIds, @DistancesM, @Latitudes, @Longitudes)
            AS u (offer_id, category, point_of_interest_id, distance_m, latitude, longitude)
        -- An offer deleted meanwhile, or a point of interest replaced by an import meanwhile, gets no row.
        WHERE EXISTS (SELECT 1 FROM housing.offer o WHERE o.id = u.offer_id)
          AND EXISTS (SELECT 1 FROM housing.point_of_interest i WHERE i.id = u.point_of_interest_id)
        ON CONFLICT (offer_id, category) DO UPDATE SET
            point_of_interest_id = excluded.point_of_interest_id,
            distance_m = excluded.distance_m,
            latitude = excluded.latitude,
            longitude = excluded.longitude
        WHERE (p.point_of_interest_id, p.distance_m, p.latitude, p.longitude)
            IS DISTINCT FROM (excluded.point_of_interest_id, excluded.distance_m, excluded.latitude, excluded.longitude);
        """;

    private static readonly int[] Categories = Enum.GetValues<PointOfInterestCategory>().Select(c => (int)c).ToArray();

    public async Task<DateTimeOffset?> GetLastImportedAtAsync(CancellationToken cancellationToken)
    {
        await using var connection = await db.OpenConnectionAsync(cancellationToken);
        return await connection.ExecuteScalarAsync<DateTimeOffset?>(new CommandDefinition(
            LastImportedAtSql,
            new { Job = ImportPointsOfInterestJob.Name, Succeeded = (int)JobRunStatus.Succeeded },
            cancellationToken: cancellationToken));
    }

    public async Task<int?> GetNewestIdAsync(CancellationToken cancellationToken)
    {
        await using var connection = await db.OpenConnectionAsync(cancellationToken);
        return await connection.ExecuteScalarAsync<int?>(new CommandDefinition(NewestIdSql, cancellationToken: cancellationToken));
    }

    public async Task<int> ReplaceAsync(
        IAsyncEnumerable<PointOfInterest> points, int minCount, double simplifyToleranceM, CancellationToken cancellationToken)
    {
        await using var connection = await db.OpenConnectionAsync(cancellationToken);
        // Without a commit, disposing the transaction rolls it back: too few points, or reading broke off, change nothing.
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(CreateStagingSql, transaction: transaction, cancellationToken: cancellationToken));

        var count = 0;
        var batch = new List<PointOfInterest>(InsertBatchSize);
        await foreach (var point in points.WithCancellation(cancellationToken))
        {
            batch.Add(point);
            count++;
            if (batch.Count == InsertBatchSize)
            {
                await InsertStagingAsync(connection, transaction, batch, simplifyToleranceM, cancellationToken);
                batch.Clear();
            }
        }

        await InsertStagingAsync(connection, transaction, batch, simplifyToleranceM, cancellationToken);
        if (count < minCount)
        {
            return count;
        }

        await connection.ExecuteAsync(new CommandDefinition(
            PublishSql, transaction: transaction, commandTimeout: PublishTimeoutSeconds, cancellationToken: cancellationToken));
        await transaction.CommitAsync(cancellationToken);
        return count;
    }

    public async Task<IReadOnlyList<OfferPoint>> ListOfferPointsAsync(CancellationToken cancellationToken)
    {
        await using var connection = await db.OpenConnectionAsync(cancellationToken);
        var rows = await connection.QueryAsync<(int OfferId, decimal Latitude, decimal Longitude)>(
            new CommandDefinition(OfferPointsSql, cancellationToken: cancellationToken));
        return rows.Select(r => new OfferPoint(r.OfferId, (double)r.Latitude, (double)r.Longitude)).ToList();
    }

    public async Task<IReadOnlyList<OfferPointOfInterest>> FindNearestAsync(
        IReadOnlyList<OfferPoint> offers, double maxDistanceM, CancellationToken cancellationToken)
    {
        await using var connection = await db.OpenConnectionAsync(cancellationToken);
        var nearest = new List<OfferPointOfInterest>();
        foreach (var batch in offers.Chunk(SearchBatchSize))
        {
            var rows = await connection.QueryAsync<(int OfferId, int Category, int PointOfInterestId, int DistanceM, double Latitude, double Longitude)>(
                new CommandDefinition(FindNearestSql, new
                {
                    OfferIds = batch.Select(o => o.OfferId).ToArray(),
                    Latitudes = batch.Select(o => o.Latitude).ToArray(),
                    Longitudes = batch.Select(o => o.Longitude).ToArray(),
                    Categories,
                    MaxDistanceM = maxDistanceM,
                }, cancellationToken: cancellationToken));
            nearest.AddRange(rows.Select(r => new OfferPointOfInterest(
                r.OfferId, (PointOfInterestCategory)r.Category, r.PointOfInterestId, r.DistanceM, r.Latitude, r.Longitude)));
        }

        return nearest;
    }

    public async Task SaveNearestAsync(
        IReadOnlyList<int> offerIds, IReadOnlyList<OfferPointOfInterest> nearest, CancellationToken cancellationToken)
    {
        await using var connection = await db.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(SaveNearestSql, new
        {
            OfferIds = offerIds.ToArray(),
            NearestOfferIds = nearest.Select(n => n.OfferId).ToArray(),
            Categories = nearest.Select(n => (int)n.Category).ToArray(),
            PointOfInterestIds = nearest.Select(n => n.PointOfInterestId).ToArray(),
            DistancesM = nearest.Select(n => n.DistanceM).ToArray(),
            Latitudes = nearest.Select(n => n.Latitude).ToArray(),
            Longitudes = nearest.Select(n => n.Longitude).ToArray(),
        }, transaction, cancellationToken: cancellationToken));
        await transaction.CommitAsync(cancellationToken);
    }

    private static async Task InsertStagingAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        List<PointOfInterest> batch,
        double simplifyToleranceM,
        CancellationToken cancellationToken)
    {
        if (batch.Count == 0)
        {
            return;
        }

        await connection.ExecuteAsync(new CommandDefinition(InsertStagingSql, new
        {
            ToleranceM = simplifyToleranceM,
            Categories = batch.Select(p => (int)p.Category).ToArray(),
            Names = batch.Select(p => p.Name).ToArray(),
            OsmElements = batch.Select(p => p.OsmElement).ToArray(),
            GeoJsons = batch.Select(p => p.Geom).ToArray(),
        }, transaction, cancellationToken: cancellationToken));
    }
}
