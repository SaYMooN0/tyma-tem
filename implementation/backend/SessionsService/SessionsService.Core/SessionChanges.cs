using Shared.Domain.Tests;

namespace SessionsService.Core;

public sealed record SessionChanges(
    string? Name,
    string[]? GroupIds,
    Guid[]? StudentIds,
    SessionTime? Start,
    SessionTime? End,
    AttemptLimitChange? AttemptLimit = null,
    bool? MonitoringEnabled = null,
    bool? ObfuscationEnabled = null,
    bool? BlockSuspiciousActions = null
);

public sealed record AttemptLimitChange(int? Value);