using System.Text.Json;
using Shared.Domain.Errors;
using Shared.Domain.Ids;

namespace TestTakingService.Core;

public interface IAttempts
{
    Task<ErrOr<AttemptView>> Start(Guid session, UserId user, string? key, CancellationToken ct, Delivery delivery = Delivery.Plain);
    Task<ErrOr<AttemptView>> Get(AttemptId attempt, UserId user, CancellationToken ct);
    Task<ErrOr<AttemptView>> GetReview(AttemptId attempt, UserId user, CancellationToken ct, Delivery delivery = Delivery.Plain);
    Task<QuestionBroadcast?> Broadcast(Guid session, long version, CancellationToken ct);
    Task<MonitoringWindow?> GetMonitoringWindow(AttemptId attempt, UserId user, Guid session, CancellationToken ct, bool includeQuestions = true);
    Task<ErrOr<AttemptView>> Save(AttemptId attempt, Guid question, UserId user, JsonElement answer, CancellationToken ct);
    Task<ErrOr<AttemptView>> Move(AttemptId attempt, UserId user, int position, CancellationToken ct, Delivery delivery = Delivery.Plain);
    Task<ErrOr<AttemptView>> Submit(AttemptId attempt, UserId user, CancellationToken ct);
}