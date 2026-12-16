using System.Text.Json.Serialization;
using Shared.Domain.Errors;
using Shared.Domain.Serialization;

namespace Shared.Domain.Ids;

[JsonConverter(typeof(DraftTestIdJsonConverter))]
public sealed record DraftTestId
{
    private DraftTestId(Guid value) => Value = value;
    public Guid Value { get; }

    public static ErrOr<DraftTestId> Parse(Guid value) => value != Guid.Empty
        ? new Ok<DraftTestId>(new(value))
        : Err.Field("invalid_draft_test_id", "draftTestId", "Укажите непустой идентификатор.");

    public static DraftTestId Create(Guid value) => Parse(value) is Ok<DraftTestId> valid
        ? valid.Value
        : throw new InvalidDataException("Invalid DraftTestId.");
}