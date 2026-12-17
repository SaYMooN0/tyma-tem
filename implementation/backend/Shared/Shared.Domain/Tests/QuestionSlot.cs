using System.Text.Json.Serialization;

namespace Shared.Domain.Tests;

public sealed record QuestionSlot(
    Guid SlotId,
    SlotKind Kind,
    Guid[]? QuestionIds,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? GroupId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] QuestionFilter? Filter = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? QuestionDurationSeconds = null
);
public sealed record QuestionFilter(decimal Points, string? Category = null);
