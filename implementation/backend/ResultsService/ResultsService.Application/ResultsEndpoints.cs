using ResultsService.Core;
using Shared.Auth;
using Shared.Domain.Errors;
using Shared.Domain.Ids;
using Shared.Domain.Users;
using Shared.WebApplication.Results;

namespace ResultsService.Application;

internal static class ResultsEndpoints
{
    internal static void MapResultsRoutes(this WebApplication app) {
        var results = app.MapGroup("/sessions/{sessionId:guid}/results").RequireAuthorization("Teacher");
        results.MapGet("", Find);
        results.MapPut("/{studentId:guid}/selected-attempt", Select);

        var history = app.MapGroup("/me").RequireAuthorization("Student");
        history.MapGet("/results", History);
    }

    private static async Task<IResult> Find(
        Guid sessionId, HttpContext context, IResultsRepository repository, CancellationToken ct) {
        if (sessionId == Guid.Empty) {
            return ApiError.Result(ResultsErrors.NotFound);
        }
        if (context.GetUserCtx() is not TeacherUserCtx teacher) {
            return TypedResults.Forbid();
        }

        return await repository.FindSession(SessionId.Create(sessionId), teacher.UserId, ct) switch {
            Err error => ApiError.Result(error),
            Ok<SessionResults> success => ApiSuccess.Ok(SessionResponse.From(success.Value))
        };
    }

    private static async Task<IResult> Select(Guid sessionId, Guid studentId, SelectAttemptRequest request,
        HttpContext context, IResultsRepository repository, CancellationToken ct) {
        if (sessionId == Guid.Empty) {
            return ApiError.Result(ResultsErrors.NotFound);
        }
        if (context.GetUserCtx() is not TeacherUserCtx teacher) {
            return TypedResults.Forbid();
        }
        if (studentId == Guid.Empty || request.AttemptId is not { } attemptId || attemptId == Guid.Empty) {
            return ApiError.Result(ResultsErrors.InvalidSelection);
        }

        return await repository.Select(SessionId.Create(sessionId), teacher.UserId,
            UserId.Create(studentId), AttemptId.Create(attemptId), ct) switch {
                Err error => ApiError.Result(error),
                Ok<ResultParticipant> success => ApiSuccess.Ok(ParticipantResponse.From(success.Value, canShowGrades: true))
            };
    }

    private static async Task<IResult> History(
        HttpContext context, IResultsRepository repository, TimeProvider time, CancellationToken ct) {
        if (context.GetUserCtx() is not StudentUserCtx student) {
            return TypedResults.Forbid();
        }

        var rows = await repository.FindStudent(student.UserId, ct);
        var now = time.GetUtcNow();
        return ApiSuccess.Items(rows.Select(row => HistoryResponse.From(row, now)).ToArray());
    }
}