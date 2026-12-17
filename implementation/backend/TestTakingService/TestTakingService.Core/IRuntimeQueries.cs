using Shared.Domain.Errors;
using Shared.Domain.Ids;

namespace TestTakingService.Core;

public sealed record SessionActivity(Guid SessionId, Guid TestId, string Name, DateTimeOffset? StartsAt,
    DateTimeOffset? FinishedAt, RuntimeStatus Status, int Attempts);

public sealed record TimelineEntry(Guid StudentId, Guid AttemptId, int AttemptNumber,
    DateTimeOffset At, int? Position, Guid? QuestionId, string Kind);

public sealed record SubmissionMetric(Guid SessionId, string SessionName, DateTimeOffset ClosedAt,
    int Started, int Accepted, bool Pilot);

public interface IRuntimeQueries
{
    Task<IReadOnlyList<SubmissionMetric>> SubmissionMetrics(UserId teacher, CancellationToken ct);
    Task<bool> SetSubmissionPilot(UserId teacher, Guid sessionId, bool pilot, CancellationToken ct);
    Task<ErrOr<IReadOnlyList<TimelineEntry>>> Timeline(Guid session, UserId teacher, Guid? attemptId, CancellationToken ct,
        DateTimeOffset? after = null, int? known = null);
    Task<IReadOnlyList<SessionActivity>> Activity(UserId teacher, Guid? testId, CancellationToken ct);
    Task<ErrOr<RuntimeView>> GetRuntime(Guid session, UserId user, bool teacher, CancellationToken ct, bool omitQuestion = false);
    Task<ErrOr<long>> GetStateVersion(Guid session, UserId user, bool teacher, CancellationToken ct);
}