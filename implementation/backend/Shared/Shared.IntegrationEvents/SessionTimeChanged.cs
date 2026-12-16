namespace Shared.IntegrationEvents;

public sealed record SessionTimeChanged(
    Guid SessionId,
    int SessionRevision,
    DateTimeOffset? StartsAt,
    DateTimeOffset? EndsAt
) : IntegrationEvent;