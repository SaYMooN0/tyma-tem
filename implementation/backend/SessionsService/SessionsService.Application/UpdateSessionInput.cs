using SessionsService.Core;
using Shared.Domain.Tests;

namespace SessionsService.Application;

internal sealed record UpdateSessionInput(
    string? Name,
    string[]? GroupIds,
    Guid[]? StudentIds,
    SessionTime? Start,
    SessionTime? End,
    bool? MonitoringEnabled = null,
    bool? ObfuscationEnabled = null,
    bool? BlockSuspiciousActions = null
)
{
    // An omitted limit keeps the current value. An explicit null removes the cap.
    public int? MaxAttempts
    {
        get => AttemptLimit?.Value;
        init => AttemptLimit = new(value);
    }

    internal AttemptLimitChange? AttemptLimit { get; private init; }
}