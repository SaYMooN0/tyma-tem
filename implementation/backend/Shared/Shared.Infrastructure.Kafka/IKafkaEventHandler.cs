using Npgsql;
using Shared.IntegrationEvents;

namespace Shared.Infrastructure.Kafka;

public interface IKafkaEventHandler
{
    IReadOnlyCollection<string> Topics { get; }
    Task Handle(EventEnvelope e, NpgsqlConnection db, NpgsqlTransaction tx, CancellationToken ct);
}