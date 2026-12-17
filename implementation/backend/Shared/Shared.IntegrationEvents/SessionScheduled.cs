using Shared.Domain.Ids;
using Shared.Domain;

namespace Shared.IntegrationEvents;

public sealed record SessionScheduled(
    Guid SessionId,
    int SessionRevision,
    TestId TestId,
    Guid SupervisorId,
    string SessionName,
    string[] GroupIds,
    Guid[] StudentIds,
    DateTimeOffset? StartsAt,
    DateTimeOffset? EndsAt,
    int? MaxAttempts,
    bool MonitoringEnabled = true,
    bool ObfuscationEnabled = false,
    bool BlockSuspiciousActions = false
) : IntegrationEvent;