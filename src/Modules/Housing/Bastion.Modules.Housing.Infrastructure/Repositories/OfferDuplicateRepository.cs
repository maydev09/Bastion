using Bastion.Modules.Housing.Application.Abstractions;
using Bastion.Modules.Housing.Domain;
using Dapper;
using Npgsql;

namespace Bastion.Modules.Housing.Infrastructure.Repositories;

public sealed class OfferDuplicateRepository(NpgsqlDataSource db) : IOfferDuplicateRepository
{
    // Only rows whose values change are written (calculated_at: when the row got its current values).
    private const string ReplaceSql = """
        DELETE FROM housing.offer_duplicate WHERE NOT offer_id = ANY(@OfferIds);
        INSERT INTO housing.offer_duplicate AS d (offer_id, first_offer_id, reason, calculated_at)
        SELECT u.offer_id, u.first_offer_id, u.reason, u.calculated_at
        FROM unnest(@OfferIds, @FirstOfferIds, @Reasons, @CalculatedAts) AS u (offer_id, first_offer_id, reason, calculated_at)
        -- An offer deleted meanwhile gets no row.
        WHERE EXISTS (SELECT 1 FROM housing.offer o WHERE o.id = u.offer_id)
          AND EXISTS (SELECT 1 FROM housing.offer o WHERE o.id = u.first_offer_id)
        ON CONFLICT (offer_id) DO UPDATE SET
            first_offer_id = excluded.first_offer_id,
            reason = excluded.reason,
            calculated_at = excluded.calculated_at
        WHERE (d.first_offer_id, d.reason) IS DISTINCT FROM (excluded.first_offer_id, excluded.reason);
        """;

    public async Task<IReadOnlyList<DuplicateInput>> ListInputsAsync(CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT id AS offer_id, seller_id, seller_reference, place_id, rooms, area_m2, floor, latitude, longitude,
                created_at, removed_at
            FROM housing.offer
            WHERE seller_id IS NOT NULL AND place_id IS NOT NULL AND rooms IS NOT NULL AND area_m2 IS NOT NULL
              AND latitude IS NOT NULL AND longitude IS NOT NULL
            """;
        await using var connection = await db.OpenConnectionAsync(cancellationToken);
        return (await connection.QueryAsync<DuplicateInput>(new CommandDefinition(sql, cancellationToken: cancellationToken))).ToList();
    }

    public async Task<IReadOnlyDictionary<int, string>> ListDescriptionsAsync(IReadOnlyList<int> offerIds, CancellationToken cancellationToken)
    {
        const string sql = "SELECT id, description FROM housing.offer WHERE id = ANY(@OfferIds) AND description IS NOT NULL";
        await using var connection = await db.OpenConnectionAsync(cancellationToken);
        var rows = await connection.QueryAsync<(int Id, string Description)>(
            new CommandDefinition(sql, new { OfferIds = offerIds.ToArray() }, cancellationToken: cancellationToken));
        return rows.ToDictionary(r => r.Id, r => r.Description);
    }

    public async Task ReplaceAsync(IReadOnlyList<OfferDuplicate> duplicates, CancellationToken cancellationToken)
    {
        await using var connection = await db.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(ReplaceSql, new
        {
            OfferIds = duplicates.Select(d => d.OfferId).ToArray(),
            FirstOfferIds = duplicates.Select(d => d.FirstOfferId).ToArray(),
            Reasons = duplicates.Select(d => (int)d.Reason).ToArray(),
            CalculatedAts = duplicates.Select(d => d.CalculatedAt).ToArray(),
        }, transaction, cancellationToken: cancellationToken));
        await transaction.CommitAsync(cancellationToken);
    }
}
