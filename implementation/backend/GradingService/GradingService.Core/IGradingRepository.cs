using Shared.Domain.Errors;
using Shared.Domain.Ids;

namespace GradingService.Core;

public interface IGradingRepository
{
    Task<ErrOr<GradingCard>> Find(AttemptId attemptId, UserId supervisorId, CancellationToken ct);
    Task<ErrOr<GradingCard>> Save(AttemptId attemptId, UserId supervisorId,
        IReadOnlyCollection<ManualGrade> grades, int revision, CancellationToken ct);
}