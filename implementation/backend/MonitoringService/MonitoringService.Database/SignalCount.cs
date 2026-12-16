namespace MonitoringService.Database;

internal sealed record SignalCount(
    int EventCount,
    bool HasGap
);