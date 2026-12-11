using Bastion.Modules.Housing.Application.Abstractions;
using Dapper;
using Npgsql;

namespace Bastion.Modules.Housing.Infrastructure.Repositories;

public sealed class OfferTextRepository(NpgsqlDataSource db) : IOfferTextRepository
{
    private const string ListOfferTextsSql = """
        SELECT id, source_id AS source, title, description
        FROM housing.offer
        WHERE id > @AfterId
        ORDER BY id
        LIMIT @Count
        """;

    private const string UpdateOfferTextsSql = """
        UPDATE housing.offer o
        SET title = u.title, description = u.description
        FROM unnest(@Ids, @Titles, @Descriptions) AS u (id, title, description)
        WHERE o.id = u.id
        """;

    // offer_change keeps a change as "column": [old, new].
    private const string ListChangeTextsSql = """
        SELECT c.id, o.source_id AS source,
            c.changes -> 'title' ->> 0 AS old_title, c.changes -> 'title' ->> 1 AS new_title,
            c.changes -> 'description' ->> 0 AS old_description, c.changes -> 'description' ->> 1 AS new_description
        FROM housing.offer_change c
        JOIN housing.offer o ON o.id = c.offer_id
        WHERE c.id > @AfterId AND c.changes ?| ARRAY['title', 'description']
        ORDER BY c.id
        LIMIT @Count
        """;

    private const string UpdateChangeTextsSql = """
        UPDATE housing.offer_change c
        SET changes = c.changes
            || CASE WHEN c.changes ? 'title'
                THEN jsonb_build_object('title', jsonb_build_array(u.old_title, u.new_title)) ELSE '{}' END
            || CASE WHEN c.changes ? 'description'
                THEN jsonb_build_object('description', jsonb_build_array(u.old_description, u.new_description)) ELSE '{}' END
        FROM unnest(@Ids, @OldTitles, @NewTitles, @OldDescriptions, @NewDescriptions)
            AS u (id, old_title, new_title, old_description, new_description)
        WHERE c.id = u.id
        """;

    public async Task<IReadOnlyList<StoredOfferText>> ListOfferTextsAsync(int afterId, int count, CancellationToken cancellationToken)
    {
        await using var connection = await db.OpenConnectionAsync(cancellationToken);
        var rows = await connection.QueryAsync<StoredOfferText>(new CommandDefinition(
            ListOfferTextsSql, new { AfterId = afterId, Count = count }, cancellationToken: cancellationToken));
        return rows.ToList();
    }

    public async Task UpdateOfferTextsAsync(IReadOnlyList<StoredOfferText> texts, CancellationToken cancellationToken)
    {
        await using var connection = await db.OpenConnectionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(UpdateOfferTextsSql, new
        {
            Ids = texts.Select(t => t.Id).ToArray(),
            Titles = texts.Select(t => t.Title).ToArray(),
            Descriptions = texts.Select(t => t.Description).ToArray(),
        }, cancellationToken: cancellationToken));
    }

    public async Task<IReadOnlyList<StoredChangeText>> ListChangeTextsAsync(int afterId, int count, CancellationToken cancellationToken)
    {
        await using var connection = await db.OpenConnectionAsync(cancellationToken);
        var rows = await connection.QueryAsync<StoredChangeText>(new CommandDefinition(
            ListChangeTextsSql, new { AfterId = afterId, Count = count }, cancellationToken: cancellationToken));
        return rows.ToList();
    }

    public async Task UpdateChangeTextsAsync(IReadOnlyList<StoredChangeText> texts, CancellationToken cancellationToken)
    {
        await using var connection = await db.OpenConnectionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(UpdateChangeTextsSql, new
        {
            Ids = texts.Select(t => t.Id).ToArray(),
            OldTitles = texts.Select(t => t.OldTitle).ToArray(),
            NewTitles = texts.Select(t => t.NewTitle).ToArray(),
            OldDescriptions = texts.Select(t => t.OldDescription).ToArray(),
            NewDescriptions = texts.Select(t => t.NewDescription).ToArray(),
        }, cancellationToken: cancellationToken));
    }
}
