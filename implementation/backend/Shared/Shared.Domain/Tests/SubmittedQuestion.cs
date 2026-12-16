using System.Text.Json.Serialization;
using System.Text.Json;

namespace Shared.Domain.Tests;

public sealed record SubmittedQuestion(
    Guid QuestionId,
    string Content,
    decimal MaxScore,
    VariantAnswerPresentation AnswerPresentation,
    JsonElement? Answer,
    QuestionGradingRule GradingRule,
    JsonElement? ExpectedAnswer,
    string? Explanation,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ContentItem[]? ContentItems = null
);