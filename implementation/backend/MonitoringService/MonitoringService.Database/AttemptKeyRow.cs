namespace MonitoringService.Database;

internal sealed record AttemptKeyRow(
    Guid AttemptId,
    Guid SessionId,
    Guid StudentId,
    DateTime FinishedAt
);