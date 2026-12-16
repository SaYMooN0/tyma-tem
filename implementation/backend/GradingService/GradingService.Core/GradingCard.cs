namespace GradingService.Core;

public sealed record GradingCard(
    GradingWork Work,
    MonitoringSummary? Monitoring
);