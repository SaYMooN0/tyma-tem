using MonitoringService.Core;
using Shared.Domain.Errors;
using Shared.Domain.Tests;

namespace MonitoringService.Database;

internal sealed record AttemptRow(
    Guid AttemptId,
    Guid SessionId,
    Guid StudentId,
    DateTime? FinishedAt,
    DateTime? GatherAfter,
    DateTime? GatheredAt,
    string? LogStatus,
    int? EventCount,
    DateTime? StartedAt
)
{
    public LogSummary ToSummary() => new(
        ReadScope(AttemptId, SessionId, StudentId), FinishedAt, GatherAfter, GatheredAt, LogStatus switch {
            nameof(MonitoringLogStatus.Ready) => MonitoringLogStatus.Ready,
            nameof(MonitoringLogStatus.Incomplete) => MonitoringLogStatus.Incomplete,
            null => null,
            _ => throw new InvalidDataException("The stored monitoring log status is invalid.")
        }, EventCount);

    internal static AttemptScope ReadScope(Guid attemptId, Guid sessionId, Guid studentId) =>
        AttemptScope.Parse(attemptId, sessionId, studentId) is Ok<AttemptScope> scope
            ? scope.Value
            : throw new InvalidDataException("The stored monitoring scope is invalid.");
}