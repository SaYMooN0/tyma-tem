using Shared.Domain.Ids;
using Shared.Domain.Tests;
using Shared.Domain;

namespace Shared.IntegrationEvents;

public sealed record SessionPreparationRequested(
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
    ResultVisibility ResultVisibility,
    bool MonitoringEnabled = true,
    bool ObfuscationEnabled = false,
    bool BlockSuspiciousActions = false
) : IntegrationEvent;