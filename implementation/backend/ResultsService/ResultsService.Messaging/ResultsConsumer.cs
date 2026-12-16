using Microsoft.Extensions.Logging;
using Npgsql;
using ResultsService.Database;
using Shared.Domain.Errors;
using Shared.Infrastructure.Kafka;
using Shared.IntegrationEvents;

namespace ResultsService.Messaging;

internal sealed class ResultsConsumer(IResultsProjection projection, ILogger<ResultsConsumer> logger) : IKafkaEventHandler
{
    public IReadOnlyCollection<string> Topics { get; } =
        [TopicNames.NewUserAdded, TopicNames.SessionUpdated, TopicNames.SessionFinished, TopicNames.AttemptFinished,
            TopicNames.AttemptGraded];

    public async Task Handle(EventEnvelope e, NpgsqlConnection db, NpgsqlTransaction tx, CancellationToken ct) {
        if (await projection.Apply(e.Body, db, tx, ct) is Err error) {
            logger.LogWarning("Rejected results event {EventType} ({EventId}): {ErrorCode}.",
                e.EventType, e.EventId, error.Code);
        }
    }
}