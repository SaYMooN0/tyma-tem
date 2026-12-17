using System.Text.Json.Serialization;
using System.Text.Json;

namespace Shared.Domain.Tests;

public sealed record Question(
    Guid QuestionId,
    string? Content,
    decimal MaxPoints,
    QuestionType Kind,
    string? Explanation = null,
    Choice[]? Choices = null,
    Choice[]? Items = null,
    Choice[]? Categories = null,
    JsonElement? ExpectedAnswer = null,
    AnswerOrder AnswerOrder = AnswerOrder.Preserve,
    QuestionGradingRule? GradingRule = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? QuestionDurationSeconds = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ContentItem[]? ContentItems = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Category = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] BankSource? BankSource = null
);

public sealed record BankSource(Guid TestId, Guid QuestionId);