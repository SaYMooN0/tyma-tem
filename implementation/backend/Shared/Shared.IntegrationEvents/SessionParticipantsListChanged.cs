using Shared.Domain.Ids;
using Shared.Domain;

namespace Shared.IntegrationEvents;

public sealed record SessionParticipantsListChanged(
    Guid SessionId,
    int SessionRevision,
    TestId TestId,
    Guid SupervisorId,
    string SessionName,
    string? TestName,
    string[] GroupIds,
    Guid[] ParticipantIds,
    DateTimeOffset? StartsAt,
    DateTimeOffset? EndsAt
) : IntegrationEvent;