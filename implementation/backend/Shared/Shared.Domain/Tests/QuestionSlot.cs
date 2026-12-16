using System.Text.Json.Serialization;

namespace Shared.Domain.Tests;

public sealed record QuestionSlot(
    Guid SlotId,
    SlotKind Kind,
    Guid[]? QuestionIds,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? MaxPoints = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? QuestionDurationSeconds = null
);