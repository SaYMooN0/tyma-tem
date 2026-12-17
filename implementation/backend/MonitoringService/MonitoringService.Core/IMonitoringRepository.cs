using Shared.Domain.Errors;
using Shared.Domain.Ids;

namespace MonitoringService.Core;

public interface IMonitoringRepository
{
    Task<ErrOr<IReadOnlyList<Guid>>> Append(
        AttemptScope attempt, IReadOnlyList<BrowserEvent> events, DateTimeOffset startedAt, DateTimeOffset now, CancellationToken ct);

    Task<ErrOr<DateTimeOffset>> Sample(
        AttemptScope attempt, PresenceSample sample, DateTimeOffset startedAt, DateTimeOffset now, CancellationToken ct);

    Task<ErrOr<AttemptLog>> GetAttempt(AttemptId attempt, UserId supervisor, int offset, int limit, CancellationToken ct);
    Task<ErrOr<SignalPage>> GetSession(SessionId session, UserId supervisor, int offset, int limit, CancellationToken ct,
        DateTimeOffset? after = null, int? known = null);
    Task GatherDue(DateTimeOffset now, CancellationToken ct);
}