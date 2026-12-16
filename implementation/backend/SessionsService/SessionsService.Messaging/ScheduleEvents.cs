using Npgsql;
using SessionsService.Database;
using Shared.Infrastructure.Kafka;
using Shared.IntegrationEvents;

namespace SessionsService.Messaging;

internal sealed class ScheduleEvents(ISessionProjection store) : IKafkaEventHandler
{
    public IReadOnlyCollection<string> Topics { get; } = [TopicNames.TestCreated, TopicNames.SessionFinished];

    public Task Handle(EventEnvelope e, NpgsqlConnection db, NpgsqlTransaction tx, CancellationToken ct) => e.Body switch {
        TestCreated publication => store.ApplyCreated(db, tx, publication, ct),
        SessionFinished finished => store.ApplyFinished(db, tx, finished, ct),
        _ => Task.CompletedTask
    };
}