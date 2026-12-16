using Npgsql;
using Shared.Infrastructure.Kafka;
using Shared.IntegrationEvents;

namespace TestTakingService.Database;

internal sealed class MarkAttemptSent : IOutboxAcknowledgement
{
    public Task Acknowledge(string eventType, string key, NpgsqlConnection db, NpgsqlTransaction tx, CancellationToken ct) =>
        eventType == nameof(AttemptFinished) && Guid.TryParse(key, out var id)
            ? PostgresRuntime.MarkSent(db, tx, id, ct) : Task.CompletedTask;
}