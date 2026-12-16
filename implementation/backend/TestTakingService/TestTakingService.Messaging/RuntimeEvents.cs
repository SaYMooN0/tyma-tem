using Npgsql;
using Shared.Infrastructure.Kafka;
using Shared.IntegrationEvents;
using TestTakingService.Database;

namespace TestTakingService.Messaging;

internal sealed class RuntimeEvents(IRuntimeProjection runtime) : IKafkaEventHandler
{
    public IReadOnlyCollection<string> Topics { get; } =
        [TopicNames.NewUserAdded, TopicNames.TestCreated, TopicNames.SessionUpdated, TopicNames.SessionFinished];

    public Task Handle(EventEnvelope e, NpgsqlConnection db, NpgsqlTransaction tx, CancellationToken ct) =>
        runtime.Apply(e.Body, db, tx, ct);
}