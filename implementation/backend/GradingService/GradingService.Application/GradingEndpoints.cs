using GradingService.Core;
using Shared.Auth;
using Shared.Domain.Errors;
using Shared.Domain.Ids;
using Shared.Domain.Users;
using Shared.WebApplication.Results;

namespace GradingService.Application;

internal static class GradingEndpoints
{
    internal static void MapGradingRoutes(this WebApplication app) {
        var attempts = app.MapGroup("/attempts/{attemptId:guid}").RequireAuthorization("Teacher");
        attempts.MapGet("/grading", Find);
        attempts.MapPut("/grades", Save);
    }

    private static async Task<IResult> Find(
        Guid attemptId, HttpContext context, IGradingRepository repository, CancellationToken ct) {
        if (attemptId == Guid.Empty) {
            return ApiError.Result(GradingErrors.NotFound);
        }
        if (context.GetUserCtx() is not TeacherUserCtx teacher) {
            return TypedResults.Forbid();
        }

        return ToHttp(await repository.Find(AttemptId.Create(attemptId), teacher.UserId, ct));
    }

    private static async Task<IResult> Save(
        Guid attemptId, SaveGradesRequest request, HttpContext context, IGradingRepository repository, CancellationToken ct) {
        if (attemptId == Guid.Empty) {
            return ApiError.Result(GradingErrors.NotFound);
        }
        if (context.GetUserCtx() is not TeacherUserCtx teacher) {
            return TypedResults.Forbid();
        }
        if (request.Revision is not { } revision || revision < 0)
            return ApiError.Result(Err.Field("invalid_revision", "revision", "Откройте актуальную версию работы."));
        if (request.QuestionGrades is not { Length: > 0 } grades) {
            return ApiError.Result(GradingErrors.InvalidGrades("Укажите хотя бы один ручной балл."));
        }

        var changes = new List<ManualGrade>(grades.Length);
        Dictionary<string, string[]> errors = [];
        for (var index = 0; index < grades.Length; index++) {
            var grade = grades[index];
            if (grade?.QuestionId is null || grade.QuestionId == Guid.Empty)
                errors[$"questionGrades[{index}].questionId"] = ["Укажите вопрос."];
            if (grade?.Score is not >= 0m)
                errors[$"questionGrades[{index}].score"] = ["Укажите неотрицательный балл."];
            if (grade is { QuestionId: { } id, Score: { } score }) changes.Add(new(id, score));
        }
        if (errors.Count > 0)
            return ApiError.Result(new Err(ErrKind.Validation, "invalid_question_grades", "Проверьте баллы.", errors));

        return ToHttp(await repository.Save(AttemptId.Create(attemptId), teacher.UserId, changes, revision, ct));
    }

    private static IResult ToHttp(ErrOr<GradingCard> result) => result switch {
        Err error => ApiError.Result(error),
        Ok<GradingCard> success => ApiSuccess.Ok(GradingResponse.From(success.Value))
    };
}