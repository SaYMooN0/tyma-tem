using Shared.Domain.Ids;
using Shared.Domain.Tests;

namespace SessionsService.Core;

public sealed record SessionDetails(
    Guid SessionId,
    TestId TestId,
    Guid SupervisorId,
    string Name,
    string[] GroupIds,
    Guid[] StudentIds,
    SessionTime Start,
    SessionTime End,
    int? MaxAttempts,
    ResultVisibility ResultVisibility,
    int Revision,
    SessionStatus Status,
    DateTimeOffset? FinishedAt,
    NavigationMode? Navigation,
    string? TestName,
    bool MonitoringEnabled = true,
    bool ObfuscationEnabled = false,
    bool OptionsLocked = false,
    bool BlockSuspiciousActions = false
)
{
    public DateTimeOffset? StartsAt => Start.At;
    public DateTimeOffset? EndsAt => End.At;
    public bool Cancelled => Status == SessionStatus.Cancelled;
}