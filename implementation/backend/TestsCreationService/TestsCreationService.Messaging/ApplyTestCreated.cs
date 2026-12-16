using Npgsql;
using Shared.Infrastructure.Kafka;
using Shared.IntegrationEvents;
using TestsCreationService.Database;

namespace TestsCreationService.Messaging;

internal sealed class ApplyTestCreated(IDraftPublicationProjection drafts) : IKafkaEventHandler
{
    public IReadOnlyCollection<string> Topics { get; } = [TopicNames.TestCreated];

    public Task Handle(EventEnvelope e, NpgsqlConnection db, NpgsqlTransaction tx, CancellationToken ct) =>
        e.Body is TestCreated publication ? drafts.Apply(db, tx, publication, ct) : Task.CompletedTask;
}