namespace Shared.Domain.Tests;

public sealed record QuestionGradingRule(
    GradingMode Mode,
    string? Pattern = null
);