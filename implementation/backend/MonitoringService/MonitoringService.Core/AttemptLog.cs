namespace MonitoringService.Core;

public sealed record AttemptLog(
    LogSummary Summary,
    SignalPage Signals,
    DateTimeOffset? StartedAt,
    Presence Presence
);