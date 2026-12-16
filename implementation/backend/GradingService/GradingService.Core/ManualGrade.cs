namespace GradingService.Core;

public sealed record ManualGrade(
    Guid QuestionId,
    decimal Score
);