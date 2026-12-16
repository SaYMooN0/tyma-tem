using System.Text.Json.Serialization;
using System.Text.Json;

namespace Shared.Domain.Tests;

public sealed record VariantQuestion(
    Guid QuestionId,
    string Content,
    decimal MaxScore,
    VariantAnswerPresentation AnswerPresentation,
    QuestionGradingRule GradingRule,
    JsonElement? ExpectedAnswer,
    string? Explanation,
    int? QuestionDurationSeconds = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ContentItem[]? ContentItems = null
);