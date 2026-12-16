using Shared.Domain.Tests;

namespace MonitoringService.Core;

public sealed record LogSummary(
    AttemptScope Attempt,
    DateTimeOffset? FinishedAt,
    DateTimeOffset? GatherAfter,
    DateTimeOffset? GatheredAt,
    MonitoringLogStatus? Status,
    int? EventCount
)
{
    public LogState State => GatheredAt.HasValue ? LogState.Gathered
        : FinishedAt.HasValue ? LogState.WaitingForBufferedEvents
        : LogState.Collecting;
}