using Npgsql;

namespace Shared.Infrastructure.Kafka;

public interface IOutboxAcknowledgement
{
    Task Acknowledge(string eventType, string key, NpgsqlConnection db, NpgsqlTransaction tx, CancellationToken ct);
}