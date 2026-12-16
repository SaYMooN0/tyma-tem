using Shared.Domain.Tests;
using Shared.Domain;

namespace Shared.IntegrationEvents;

public sealed record MonitoringLogsGathered(
    Guid AttemptId,
    Guid SessionId,
    Guid StudentId,
    Guid LogId,
    MonitoringLogStatus Status,
    int EventCount,
    DateTimeOffset GatheredAt
) : IntegrationEvent;