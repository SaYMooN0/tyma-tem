namespace GradingService.Application;

internal sealed record SaveGradesRequest(QuestionGradeInput?[]? QuestionGrades, int? Revision);