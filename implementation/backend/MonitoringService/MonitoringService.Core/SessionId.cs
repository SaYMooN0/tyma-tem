using Shared.Domain.Errors;

namespace MonitoringService.Core;

public sealed record SessionId
{
    private SessionId(Guid value) => Value = value;
    public Guid Value { get; }

    public static ErrOr<SessionId> Parse(Guid value) => value != Guid.Empty
        ? new Ok<SessionId>(new(value))
        : Err.Field("invalid_session_id", "sessionId", "Укажите непустой идентификатор.");

    public static SessionId Create(Guid value) => Parse(value) is Ok<SessionId> valid
        ? valid.Value
        : throw new InvalidDataException("Invalid SessionId.");
}