using Shared.Domain.Tests;

namespace SessionsService.Application;

internal sealed record CreateSessionInput(
    Guid TestId,
    string? Name,
    string[]? GroupIds,
    Guid[]? StudentIds,
    SessionTime? Start,
    SessionTime? End,
    int? MaxAttempts,
    bool MonitoringEnabled = true,
    bool ObfuscationEnabled = false,
    bool BlockSuspiciousActions = false
);