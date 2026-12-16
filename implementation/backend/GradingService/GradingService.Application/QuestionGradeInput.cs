namespace GradingService.Application;

internal sealed record QuestionGradeInput(
    Guid? QuestionId,
    decimal? Score
);