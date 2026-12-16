using Shared.Domain.Errors;
using Shared.Domain.Ids;

namespace MonitoringService.Core;

public sealed record AttemptScope
{
    private AttemptScope(AttemptId attemptId, SessionId sessionId, UserId studentId) {
        AttemptId = attemptId;
        SessionId = sessionId;
        StudentId = studentId;
    }

    public AttemptId AttemptId { get; }
    public SessionId SessionId { get; }
    public UserId StudentId { get; }

    public static ErrOr<AttemptScope> Parse(Guid attemptId, Guid sessionId, Guid studentId) =>
        attemptId == Guid.Empty || sessionId == Guid.Empty || studentId == Guid.Empty
            ? new Err(ErrKind.Validation, "invalid_monitoring_scope", "Некорректные идентификаторы попытки.")
            : new Ok<AttemptScope>(new(AttemptId.Create(attemptId), SessionId.Create(sessionId), UserId.Create(studentId)));
}