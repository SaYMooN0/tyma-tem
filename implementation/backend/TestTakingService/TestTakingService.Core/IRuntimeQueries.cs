using Shared.Domain.Errors;
using Shared.Domain.Ids;

namespace TestTakingService.Core;

public sealed record SessionActivity(Guid SessionId, Guid TestId, string Name, DateTimeOffset? StartsAt,
    DateTimeOffset? FinishedAt, RuntimeStatus Status, int Attempts);

public interface IRuntimeQueries
{
    Task<IReadOnlyList<SessionActivity>> Activity(UserId teacher, Guid? testId, CancellationToken ct);
    Task<ErrOr<RuntimeView>> GetRuntime(Guid session, UserId user, bool teacher, CancellationToken ct);
    Task<ErrOr<long>> GetStateVersion(Guid session, UserId user, bool teacher, CancellationToken ct);
}