using Shared.Domain.Tests;
using Shared.Domain;

namespace Shared.IntegrationEvents;

public sealed record SessionFinishRequested(
    Guid SessionId,
    int SessionRevision,
    DateTimeOffset CutoffAt,
    SessionFinishReason Reason
) : IntegrationEvent;