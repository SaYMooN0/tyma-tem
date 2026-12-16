using System.Text.Json.Serialization;
using Shared.Domain.Errors;
using Shared.Domain.Serialization;

namespace Shared.Domain.Ids;

[JsonConverter(typeof(TestIdJsonConverter))]
public sealed record TestId
{
    private TestId(Guid value) => Value = value;
    public Guid Value { get; }

    public static ErrOr<TestId> Parse(Guid value) => value != Guid.Empty
        ? new Ok<TestId>(new(value))
        : Err.Field("invalid_test_id", "testId", "Укажите непустой идентификатор.");

    public static TestId Create(Guid value) => Parse(value) is Ok<TestId> valid
        ? valid.Value
        : throw new InvalidDataException("Invalid TestId.");
}