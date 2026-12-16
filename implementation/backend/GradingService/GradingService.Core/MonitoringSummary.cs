using Shared.Domain.Tests;

namespace GradingService.Core;

public sealed record MonitoringSummary(
    Guid LogId,
    MonitoringLogStatus Status,
    int EventCount,
    DateTimeOffset GatheredAt
);