using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MonitoringService.Core;
using Npgsql;
using Shared.Domain.Errors;
using Shared.Domain.Ids;
using Shared.Infrastructure.Kafka;
using Shared.IntegrationEvents;

namespace MonitoringService.Messaging;

internal sealed class MonitoringEventHandler(
    IMonitoringProjection monitoring,
    IOptions<MonitoringOptions> options,
    TimeProvider clock,
    ILogger<MonitoringEventHandler> logger) : IKafkaEventHandler
{
    public IReadOnlyCollection<string> Topics { get; } = [TopicNames.SessionUpdated, TopicNames.AttemptFinished];

    public async Task Handle(
        EventEnvelope envelope, NpgsqlConnection connection, NpgsqlTransaction transaction, CancellationToken ct) {
        var result = await (envelope.Body switch {
            SessionParticipantsListChanged access => UpdateAccess(access, transaction, ct),
            AttemptFinished finished => CompleteAttempt(finished, transaction, ct),
            _ => Task.FromResult<ErrOrNothing>(new Ok())
        });
        if (result is Err error) {
            logger.LogWarning("Rejected monitoring event {EventType} ({EventId}): {ErrorCode}.",
                envelope.EventType, envelope.EventId, error.Code);
        }
    }

    private async Task<ErrOrNothing> UpdateAccess(
        SessionParticipantsListChanged access, NpgsqlTransaction transaction, CancellationToken ct) {
        if (access.SessionId == Guid.Empty || access.SupervisorId == Guid.Empty || access.SessionRevision < 0) {
            return new Err(ErrKind.Validation, "invalid_monitoring_ownership", "Invalid session ownership event.");
        }

        await monitoring.UpdateSessionAccess(SessionId.Create(access.SessionId), UserId.Create(access.SupervisorId),
            access.SessionRevision, transaction, ct);
        return new Ok();
    }

    private async Task<ErrOrNothing> CompleteAttempt(
        AttemptFinished finished, NpgsqlTransaction transaction, CancellationToken ct) {
        var scope = AttemptScope.Parse(finished.AttemptId, finished.SessionId, finished.StudentId);
        if (scope is not Ok<AttemptScope> attempt || finished.FinishedAt == default) {
            return new Err(ErrKind.Validation, "invalid_attempt_completion", "Invalid attempt completion event.");
        }

        var now = clock.GetUtcNow();
        var finishedAt = finished.FinishedAt.ToUniversalTime();
        var gatherAfter = (finishedAt > now ? finishedAt : now).AddSeconds(options.Value.BufferSeconds);
        return await monitoring.SetAttemptFinished(attempt.Value, finished.StartedAt, finishedAt, gatherAfter, transaction, ct);
    }
}