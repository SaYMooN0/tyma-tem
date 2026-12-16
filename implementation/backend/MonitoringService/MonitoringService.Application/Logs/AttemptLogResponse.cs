using MonitoringService.Core;
using Shared.Domain.Tests;

namespace MonitoringService.Application;

internal sealed record AttemptLogResponse(
    Guid AttemptId,
    Guid SessionId,
    Guid StudentId,
    LogState State,
    DateTimeOffset? FinishedAt,
    DateTimeOffset? GatherAfter,
    DateTimeOffset? GatheredAt,
    MonitoringLogStatus? Status,
    int? EventCount,
    IReadOnlyList<EventDto> Events,
    int? NextOffset,
    DateTimeOffset? StartedAt,
    PresenceInterval[] Intervals,
    long AwayMs,
    long UnknownMs,
    long DurationMs,
    DateTimeOffset? LastPresenceAt,
    DateTimeOffset ObservedAt
)
{
    public static AttemptLogResponse From(AttemptLog log) {
        var summary = log.Summary;
        return new AttemptLogResponse(
            summary.Attempt.AttemptId.Value, summary.Attempt.SessionId.Value, summary.Attempt.StudentId.Value,
            summary.State, summary.FinishedAt, summary.GatherAfter, summary.GatheredAt,
            summary.Status, summary.EventCount, log.Signals.Items.Select(EventDto.From).ToArray(),
            log.Signals.NextOffset, log.StartedAt, log.Presence.Intervals, log.Presence.AwayMs,
            log.Presence.UnknownMs, log.Presence.DurationMs, log.Presence.LastPresenceAt, log.Presence.ObservedAt);
    }
}