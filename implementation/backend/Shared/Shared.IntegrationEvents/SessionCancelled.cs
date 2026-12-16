namespace Shared.IntegrationEvents;

public sealed record SessionCancelled(
    Guid SessionId,
    int SessionRevision,
    DateTimeOffset CancelledAt
) : IntegrationEvent;