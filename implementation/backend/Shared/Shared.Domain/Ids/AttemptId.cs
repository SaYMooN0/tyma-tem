using Shared.Domain.Errors;

namespace Shared.Domain.Ids;

public sealed record AttemptId
{
    private AttemptId(Guid value) => Value = value;
    public Guid Value { get; }

    public static ErrOr<AttemptId> Parse(Guid value) => value != Guid.Empty
        ? new Ok<AttemptId>(new(value))
        : Err.Field("invalid_attempt_id", "attemptId", "Укажите непустой идентификатор.");

    public static AttemptId Create(Guid value) => Parse(value) is Ok<AttemptId> valid
        ? valid.Value
        : throw new InvalidDataException("Invalid AttemptId.");
}