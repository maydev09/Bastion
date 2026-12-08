using Bastion.Modules.Housing.Application.Abstractions;
using Bastion.Modules.Housing.Domain;
using Dapper;
using Npgsql;

namespace Bastion.Modules.Housing.Infrastructure.Repositories;

public sealed class CostComparisonRepository(NpgsqlDataSource db) : ICostComparisonRepository
{
    // The comparables go as array literals ("{1,2,3}"), as unnest cannot take an array of arrays of different lengths.
    // Only rows whose values change are written (calculated_at: when the row got its current values).
    private const string ReplaceSql = """
        DELETE FROM housing.cost_comparison c
        USING housing.offer o
        WHERE o.id = c.offer_id AND o.removed_at IS NULL AND NOT c.offer_id = ANY(@OfferIds);
        INSERT INTO housing.cost_comparison AS c (
            offer_id, expected_total, currency, difference_percent, score, comparable_offer_ids, cheaper_comparable_count,
            estimated_rent_count, farthest_km, calculated_at)
        SELECT u.offer_id, u.expected_total, u.currency, u.difference_percent, u.score, u.comparable_offer_ids::integer[],
            u.cheaper_comparable_count, u.estimated_rent_count, u.farthest_km, u.calculated_at
        FROM unnest(@OfferIds, @ExpectedTotals, @Currencies, @DifferencePercents, @Scores, @ComparableOfferIds,
            @CheaperComparableCounts, @EstimatedRentCounts, @FarthestKms, @CalculatedAts)
            AS u (offer_id, expected_total, currency, difference_percent, score, comparable_offer_ids, cheaper_comparable_count,
                estimated_rent_count, farthest_km, calculated_at)
        -- An offer deleted meanwhile gets no row.
        WHERE EXISTS (SELECT 1 FROM housing.offer o WHERE o.id = u.offer_id)
        ON CONFLICT (offer_id) DO UPDATE SET
            expected_total = excluded.expected_total,
            currency = excluded.currency,
            difference_percent = excluded.difference_percent,
            score = excluded.score,
            comparable_offer_ids = excluded.comparable_offer_ids,
            cheaper_comparable_count = excluded.cheaper_comparable_count,
            estimated_rent_count = excluded.estimated_rent_count,
            farthest_km = excluded.farthest_km,
            calculated_at = excluded.calculated_at
        WHERE (c.expected_total, c.currency, c.difference_percent, c.score, c.comparable_offer_ids, c.cheaper_comparable_count,
                c.estimated_rent_count, c.farthest_km)
            IS DISTINCT FROM (excluded.expected_total, excluded.currency, excluded.difference_percent, excluded.score,
                excluded.comparable_offer_ids, excluded.cheaper_comparable_count, excluded.estimated_rent_count, excluded.farthest_km);
        """;

    public async Task<IReadOnlyList<ComparisonInput>> ListInputsAsync(CancellationToken cancellationToken)
    {
        // The district of a neighborhood is its parent; a district without a parent is the district itself.
        const string sql = """
            SELECT o.id AS offer_id, coalesce(d.first_offer_id, o.id) AS flat_id, o.rooms, o.area_m2, o.latitude, o.longitude,
                mc.rent, mc.total, mc.rent_source, o.created_at, p.voivodeship, o.place_id,
                coalesce(dist.parent_id, o.district_id) AS district_id,
                CASE WHEN dist.parent_id IS NOT NULL THEN o.district_id END AS neighborhood_id,
                o.floor, o.building_floors, o.floor_position, o.build_year, o.building_type, o.condition, o.furnished, o.seller_type,
                o.heating, o.title, o.description
            FROM housing.offer o
            JOIN housing.monthly_cost mc ON mc.offer_id = o.id AND mc.currency = @Pln
            LEFT JOIN housing.offer_duplicate d ON d.offer_id = o.id
            LEFT JOIN housing.place p ON p.id = o.place_id
            LEFT JOIN housing.district dist ON dist.id = o.district_id
            WHERE o.removed_at IS NULL AND o.rooms > 0 AND o.area_m2 > 0 AND mc.total > 0
              AND o.latitude IS NOT NULL AND o.longitude IS NOT NULL
              AND o.id NOT IN (SELECT offer_id FROM housing.statistics_exclusion);

            SELECT f.offer_id, f.feature
            FROM housing.offer_feature f
            JOIN housing.offer o ON o.id = f.offer_id AND o.removed_at IS NULL;
            """;
        await using var connection = await db.OpenConnectionAsync(cancellationToken);
        await using var results = await connection.QueryMultipleAsync(
            new CommandDefinition(sql, new { Pln = (int)Currency.Pln }, cancellationToken: cancellationToken));
        var offers = (await results.ReadAsync<ComparisonInput>()).ToList();
        var features = (await results.ReadAsync<(int OfferId, Feature Feature)>())
            .ToLookup(f => f.OfferId, f => f.Feature);
        return offers.Select(o => o with { Features = features[o.OfferId].ToList() }).ToList();
    }

    public async Task ReplaceAsync(IReadOnlyList<CostComparison> comparisons, CancellationToken cancellationToken)
    {
        await using var connection = await db.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(ReplaceSql, new
        {
            OfferIds = comparisons.Select(c => c.OfferId).ToArray(),
            ExpectedTotals = comparisons.Select(c => c.ExpectedTotal).ToArray(),
            Currencies = comparisons.Select(c => (int)c.Currency).ToArray(),
            DifferencePercents = comparisons.Select(c => c.DifferencePercent).ToArray(),
            Scores = comparisons.Select(c => c.Score).ToArray(),
            ComparableOfferIds = comparisons.Select(c => "{" + string.Join(',', c.ComparableOfferIds) + "}").ToArray(),
            CheaperComparableCounts = comparisons.Select(c => c.CheaperComparableCount).ToArray(),
            EstimatedRentCounts = comparisons.Select(c => c.EstimatedRentCount).ToArray(),
            FarthestKms = comparisons.Select(c => c.FarthestKm).ToArray(),
            CalculatedAts = comparisons.Select(c => c.CalculatedAt).ToArray(),
        }, transaction, cancellationToken: cancellationToken));
        await transaction.CommitAsync(cancellationToken);
    }
}
