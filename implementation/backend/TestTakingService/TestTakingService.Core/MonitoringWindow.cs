namespace TestTakingService.Core;

public sealed record MonitoringWindow(
    DateTimeOffset StartedAt,
    DateTimeOffset? FinishedAt,
    Guid[] QuestionIds
);