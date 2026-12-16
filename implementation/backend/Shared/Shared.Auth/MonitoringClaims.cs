namespace Shared.Auth;

public sealed record MonitoringClaims(
    Guid AttemptId,
    Guid SessionId,
    Guid StudentId
);