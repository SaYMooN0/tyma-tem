using Dapper;
using Npgsql;
using Shared.IntegrationEvents;

namespace Shared.Infrastructure.Postgres;

public static class ProcessedEvent
{
    public static async Task<bool> TryBegin(
        NpgsqlConnection db, NpgsqlTransaction tx, EventEnvelope envelope, CancellationToken ct) =>
        await db.ExecuteAsync(new CommandDefinition("""
            INSERT INTO handled_events(event_id,event_type) VALUES (@EventId,@EventType)
            ON CONFLICT(event_id) DO NOTHING
            """, new { envelope.EventId, envelope.EventType }, tx, cancellationToken: ct)) > 0;
}