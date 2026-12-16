using Shared.Domain.Errors;
using Shared.Domain.Ids;

namespace ResultsService.Core;

public interface IResultsRepository
{
    Task<ErrOr<SessionResults>> FindSession(SessionId session, UserId teacher, CancellationToken ct);
    Task<IReadOnlyList<StudentResult>> FindStudent(UserId student, CancellationToken ct);
    Task<ErrOr<ResultParticipant>> Select(SessionId session, UserId teacher, UserId student, AttemptId attempt,
        CancellationToken ct);
}