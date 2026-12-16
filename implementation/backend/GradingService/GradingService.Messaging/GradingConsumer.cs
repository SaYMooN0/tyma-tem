using GradingService.Database;
using Microsoft.Extensions.Logging;
using Npgsql;
using Shared.Domain.Errors;
using Shared.Infrastructure.Kafka;
using Shared.IntegrationEvents;

namespace GradingService.Messaging;

internal sealed class GradingConsumer(IGradingProjection projection, ILogger<GradingConsumer> logger) : IKafkaEventHandler
{
    public IReadOnlyCollection<string> Topics { get; } = [TopicNames.AttemptFinished, TopicNames.MonitoringLogsGathered];

    public async Task Handle(EventEnvelope e, NpgsqlConnection db, NpgsqlTransaction tx, CancellationToken ct) {
        if (await projection.Apply(e.Body, db, tx, ct) is Err error) {
            logger.LogWarning("Rejected grading event {EventType} ({EventId}): {ErrorCode}.",
                e.EventType, e.EventId, error.Code);
        }
    }
}