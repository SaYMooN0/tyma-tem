namespace Shared.IntegrationEvents;

public sealed record SessionFinished(
    Guid SessionId,
    DateTimeOffset FinishedAt,
    int SubmittedAttemptCount
) : IntegrationEvent;