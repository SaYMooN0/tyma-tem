using Shared.Domain.Errors;

namespace Shared.Domain.Ids;

public sealed record UserId
{
    private UserId(Guid value) => Value = value;
    public Guid Value { get; }

    public static ErrOr<UserId> Parse(Guid value) => value != Guid.Empty
        ? new Ok<UserId>(new(value))
        : Err.Field("invalid_user_id", "userId", "Укажите непустой идентификатор.");

    public static UserId Create(Guid value) => Parse(value) is Ok<UserId> valid
        ? valid.Value
        : throw new InvalidDataException("Invalid UserId.");
}