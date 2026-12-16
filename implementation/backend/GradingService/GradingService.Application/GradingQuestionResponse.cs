using System.Text.Json.Serialization;
using System.Text.Json;
using Shared.Domain.Tests;

namespace GradingService.Application;

internal sealed record GradingQuestionResponse(
    Guid QuestionId,
    string Content,
    VariantAnswerPresentation AnswerPresentation,
    JsonElement? StudentAnswer,
    JsonElement? ExpectedAnswer,
    string? Explanation,
    QuestionGradingRule Rule,
    decimal MaxScore,
    decimal? Score,
    string? ScoreSource,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ContentItem[]? ContentItems = null
);