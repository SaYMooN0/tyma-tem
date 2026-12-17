using Shared.Domain.Ids;
using Shared.Domain.Tests;

namespace SessionsService.Core;

public sealed record NewSession(
    TestId TestId,
    string Name,
    string[] GroupIds,
    Guid[] StudentIds,
    SessionTime Start,
    SessionTime End,
    int? MaxAttempts,
    bool MonitoringEnabled = true,
    bool ObfuscationEnabled = false,
    bool BlockSuspiciousActions = false
);

public sealed record SessionTest(string Name, TestSettings Settings);