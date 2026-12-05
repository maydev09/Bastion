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
            offer_id, typical_total, currency, difference_percent, comparable_offer_ids, cheaper_comparable_count,
            estimated_rent_count, farthest_km, calculated_at)
        SELECT u.offer_id, u.typical_total, u.currency, u.difference_percent, u.comparable_offer_ids::integer[],
            u.cheaper_comparable_count, u.estimated_rent_count, u.farthest_km, u.calculated_at
        FROM unnest(@OfferIds, @TypicalTotals, @Currencies, @DifferencePercents, @ComparableOfferIds, @CheaperComparableCounts,
            @EstimatedRentCounts, @FarthestKms, @CalculatedAts)
            AS u (offer_id, typical_total, currency, difference_percent, comparable_offer_ids, cheaper_comparable_count,
                estimated_rent_count, farthest_km, calculated_at)
        -- An offer deleted meanwhile gets no row.
        WHERE EXISTS (SELECT 1 FROM housing.offer o WHERE o.id = u.offer_id)
        ON CONFLICT (offer_id) DO UPDATE SET
            typical_total = excluded.typical_total,
            currency = excluded.currency,
            difference_percent = excluded.difference_percent,
            comparable_offer_ids = excluded.comparable_offer_ids,
            cheaper_comparable_count = excluded.cheaper_comparable_count,
            estimated_rent_count = excluded.estimated_rent_count,
            farthest_km = excluded.farthest_km,
            calculated_at = excluded.calculated_at
        WHERE (c.typical_total, c.currency, c.difference_percent, c.comparable_offer_ids, c.cheaper_comparable_count,
                c.estimated_rent_count, c.farthest_km)
            IS DISTINCT FROM (excluded.typical_total, excluded.currency, excluded.difference_percent, excluded.comparable_offer_ids,
                excluded.cheaper_comparable_count, excluded.estimated_rent_count, excluded.farthest_km);
        """;

    public async Task<IReadOnlyList<ComparisonInput>> ListInputsAsync(CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT o.id AS offer_id, coalesce(d.first_offer_id, o.id) AS flat_id, o.rooms, o.area_m2, o.latitude, o.longitude,
                mc.total, mc.rent_source, o.created_at
            FROM housing.offer o
            JOIN housing.monthly_cost mc ON mc.offer_id = o.id AND mc.currency = @Pln
            LEFT JOIN housing.offer_duplicate d ON d.offer_id = o.id
            WHERE o.removed_at IS NULL AND o.rooms > 0 AND o.area_m2 > 0 AND o.latitude IS NOT NULL AND o.longitude IS NOT NULL
              AND o.id NOT IN (SELECT offer_id FROM housing.statistics_exclusion)
            """;
        await using var connection = await db.OpenConnectionAsync(cancellationToken);
        return (await connection.QueryAsync<ComparisonInput>(
            new CommandDefinition(sql, new { Pln = (int)Currency.Pln }, cancellationToken: cancellationToken))).ToList();
    }

    public async Task ReplaceAsync(IReadOnlyList<CostComparison> comparisons, CancellationToken cancellationToken)
    {
        await using var connection = await db.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(ReplaceSql, new
        {
            OfferIds = comparisons.Select(c => c.OfferId).ToArray(),
            TypicalTotals = comparisons.Select(c => c.TypicalTotal).ToArray(),
            Currencies = comparisons.Select(c => (int)c.Currency).ToArray(),
            DifferencePercents = comparisons.Select(c => c.DifferencePercent).ToArray(),
            ComparableOfferIds = comparisons.Select(c => "{" + string.Join(',', c.ComparableOfferIds) + "}").ToArray(),
            CheaperComparableCounts = comparisons.Select(c => c.CheaperComparableCount).ToArray(),
            EstimatedRentCounts = comparisons.Select(c => c.EstimatedRentCount).ToArray(),
            FarthestKms = comparisons.Select(c => c.FarthestKm).ToArray(),
            CalculatedAts = comparisons.Select(c => c.CalculatedAt).ToArray(),
        }, transaction, cancellationToken: cancellationToken));
        await transaction.CommitAsync(cancellationToken);
    }
}
