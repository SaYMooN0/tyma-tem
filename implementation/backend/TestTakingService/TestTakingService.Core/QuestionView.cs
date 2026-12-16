using System.Text.Json.Serialization;
using System.Text.Json;
using Shared.Domain.Tests;

namespace TestTakingService.Core;

public sealed record QuestionView(
    Guid QuestionId,
    int Position,
    string Content,
    decimal MaxScore,
    VariantAnswerPresentation AnswerPresentation,
    JsonElement? Answer,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] JsonElement? ExpectedAnswer = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Explanation = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ContentItem[]? ContentItems = null
);