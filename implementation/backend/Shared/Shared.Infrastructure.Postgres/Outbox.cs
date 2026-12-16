using Dapper;
using Npgsql;
using Shared.IntegrationEvents;

namespace Shared.Infrastructure.Postgres;

public static class Outbox
{
    public static Task<int> Add(NpgsqlConnection db, NpgsqlTransaction tx, string topic, Guid key,
        IntegrationEvent body, CancellationToken ct) => Add(db, tx, topic, key.ToString(), body, ct);

    public static Task<int> Add(NpgsqlConnection db, NpgsqlTransaction tx, string topic, string key,
        IntegrationEvent body, CancellationToken ct) {
        var eventId = Guid.NewGuid();
        var json = EventEnvelope.Write(eventId, DateTimeOffset.UtcNow, body);
        return db.ExecuteAsync(new CommandDefinition("""
            INSERT INTO outbox (event_id, event_type, topic, message_key, payload)
            VALUES (@EventId,@EventType,@Topic,@Key,CAST(@Json AS jsonb))
            """, new { EventId = eventId, EventType = body.GetType().Name, Topic = topic, Key = key, Json = json },
            tx, cancellationToken: ct));
    }

    public static async Task<IReadOnlyList<OutboxMessage>> ReadPending(
        NpgsqlConnection db, NpgsqlTransaction tx, CancellationToken ct) {
        // A single active publisher per schema preserves publication order for each key.
        var acquired = await db.ExecuteScalarAsync<bool>(new CommandDefinition(
            "SELECT pg_try_advisory_xact_lock(hashtext(current_schema()), 438211)", transaction: tx, cancellationToken: ct));
        if (!acquired) return [];

        return (await db.QueryAsync<OutboxMessage>(new CommandDefinition("""
            SELECT event_id,event_type,topic,message_key,
                ((payload - 'testVersionId' - 'draftId')
                  || CASE WHEN payload ? 'testVersionId' AND NOT (payload ? 'testId')
                      THEN jsonb_build_object('testId',payload->'testVersionId') ELSE '{}'::jsonb END
                  || CASE WHEN payload ? 'draftId' AND NOT (payload ? 'draftTestId')
                      THEN jsonb_build_object('draftTestId',payload->'draftId') ELSE '{}'::jsonb END)::text AS payload
            FROM outbox WHERE sent_at IS NULL ORDER BY sequence LIMIT 50
            """, transaction: tx, cancellationToken: ct))).AsList();
    }

    public static Task<int> MarkSent(NpgsqlConnection db, NpgsqlTransaction tx, Guid eventId, CancellationToken ct) =>
        db.ExecuteAsync(new CommandDefinition("UPDATE outbox SET sent_at = now() WHERE event_id = @EventId",
            new { EventId = eventId }, tx, cancellationToken: ct));
}