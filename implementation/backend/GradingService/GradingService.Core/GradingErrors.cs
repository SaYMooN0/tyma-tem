using Shared.Domain.Errors;

namespace GradingService.Core;

public static class GradingErrors
{
    public static Err NotFound => new(ErrKind.NotFound, "grading_not_found", "Работа не найдена.");

    public static Err Conflict => new(ErrKind.Conflict, "grading_conflict",
        "Баллы изменились в другой вкладке. Сверьте оценки перед сохранением.");

    public static Err InvalidGrades(string message =
        "Проверьте, что вопросы не повторяются, требуют ручной проверки, а баллы не превышают максимум.") =>
        Err.Field("invalid_question_grades", "questionGrades", message);
}