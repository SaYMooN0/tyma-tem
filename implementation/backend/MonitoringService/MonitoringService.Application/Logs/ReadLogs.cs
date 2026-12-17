using MonitoringService.Core;
using Shared.Auth;
using Shared.Domain.Errors;
using Shared.Domain.Ids;
using Shared.Domain.Users;
using Shared.WebApplication.Results;

namespace MonitoringService.Application;

internal static class ReadLogs
{
    public static async Task<IResult> GetAttempt(
        Guid attemptId, int? offset, int? limit, HttpContext context,
        IMonitoringRepository repository, CancellationToken ct) {
        if (attemptId == Guid.Empty) {
            return ApiError.Result(MonitoringErrors.NotFound);
        }
        if (context.GetUserCtx() is not TeacherUserCtx teacher) {
            return TypedResults.Forbid();
        }

        var selectedOffset = offset ?? 0;
        var selectedLimit = limit ?? 500;
        if (ValidatePage(selectedOffset, selectedLimit) is Err error) {
            return ApiError.Result(error);
        }

        return await repository.GetAttempt(AttemptId.Create(attemptId), teacher.UserId, selectedOffset, selectedLimit, ct) switch {
            Err failure => ApiError.Result(failure),
            Ok<AttemptLog> log => ApiSuccess.Ok(AttemptLogResponse.From(log.Value))
        };
    }

    public static async Task<IResult> GetSession(
        Guid sessionId, int? offset, int? limit, DateTimeOffset? after, int? known, HttpContext context,
        IMonitoringRepository repository, CancellationToken ct) {
        if (sessionId == Guid.Empty) {
            return ApiError.Result(MonitoringErrors.NotFound);
        }
        if (context.GetUserCtx() is not TeacherUserCtx teacher) {
            return TypedResults.Forbid();
        }

        var selectedOffset = offset ?? 0;
        var selectedLimit = limit ?? 200;
        if (ValidatePage(selectedOffset, selectedLimit) is Err error) {
            return ApiError.Result(error);
        }

        return await repository.GetSession(SessionId.Create(sessionId), teacher.UserId, selectedOffset, selectedLimit, ct, after, known) switch {
            Err failure => ApiError.Result(failure),
            Ok<SignalPage> log => ApiSuccess.Ok(SessionLogResponse.From(log.Value))
        };
    }

    private static ErrOrNothing ValidatePage(int offset, int limit) =>
        limit is >= 1 and <= 500 && offset >= 0 && offset <= int.MaxValue - limit
            ? new Ok()
            : Err.Field("validation_failed", limit is < 1 or > 500 ? "limit" : "offset", "Укажите допустимое смещение и от 1 до 500 событий.");
}