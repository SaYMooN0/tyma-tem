using SessionsService.Core;
using Shared.Auth;
using Shared.Domain.Errors;
using Shared.Domain.Ids;
using Shared.Domain.Tests;
using Shared.Domain.Users;
using Shared.WebApplication.Results;
using Shared.WebApplication.TestStorage;

namespace SessionsService.Application;

internal static class SessionEndpoints
{
    private sealed record Comparison(bool Pilot, decimal? BaselineMinutes);

    internal static void MapSessions(this WebApplication app) {
        var metrics = app.MapGroup("/metrics").RequireAuthorization("Teacher");
        metrics.MapGet("", async (HttpContext http, ISessions store, CancellationToken ct) =>
            http.GetUserCtx() is TeacherUserCtx teacher
                ? ApiSuccess.Items(await store.TestMetrics(teacher.UserId, ct))
                : TeacherRequired());
        metrics.MapPut("/{testId:guid}", async (Guid testId, Comparison input, HttpContext http, ISessions store,
            CancellationToken ct) => {
            if (http.GetUserCtx() is not TeacherUserCtx teacher) return TeacherRequired();
            if (input.BaselineMinutes is <= 0 or > 525600)
                return ApiError.Result(Err.Field("invalid_minutes", "baselineMinutes", "Введите время от 0 до 525600 минут, исключая ноль."));
            return await store.SetTestMetric(teacher.UserId, testId, input.Pilot, input.BaselineMinutes, ct)
                ? ApiSuccess.Ok(input)
                : ApiError.Result(new Err(ErrKind.NotFound, "test_not_found", "Замер не найден."));
        });
        app.MapGet("/internal/tests/{testId:guid}/has-open-sessions", async (Guid testId, HttpContext http,
            IConfiguration config, ISessions store, CancellationToken ct) => {
                if (!http.HasInternalAccess(config)) return Results.Forbid();
                return Results.Ok(await store.HasOpenSessions(TestId.Create(testId), ct));
            });
        var sessions = app.MapGroup("/sessions").RequireAuthorization();
        sessions.MapGet("", List);
        sessions.MapGet("/{sessionId:guid}", Get);
        sessions.MapPost("", Create).RequireAuthorization("Teacher");
        sessions.MapPatch("/{sessionId:guid}", Patch).RequireAuthorization("Teacher");
        sessions.MapPost("/{sessionId:guid}/start", (Guid sessionId, HttpContext http, ISessions store, CancellationToken ct) =>
            Command(sessionId, SessionCommand.Start, http, store, ct)).RequireAuthorization("Teacher");
        sessions.MapPost("/{sessionId:guid}/finish", (Guid sessionId, HttpContext http, ISessions store, CancellationToken ct) =>
            Command(sessionId, SessionCommand.Finish, http, store, ct)).RequireAuthorization("Teacher");
        sessions.MapPost("/{sessionId:guid}/cancel", (Guid sessionId, HttpContext http, ISessions store, CancellationToken ct) =>
            Command(sessionId, SessionCommand.Cancel, http, store, ct)).RequireAuthorization("Teacher");
    }

    private static async Task<IResult> List(Guid? testId, DateTimeOffset? from, DateTimeOffset? to,
        HttpContext http, ISessions store, CancellationToken ct) {
        Dictionary<string, string[]> errors = [];
        if (from > to) errors["to"] = ["Проверьте границы периода."];
        if (testId == Guid.Empty) errors["testId"] = ["Проверьте идентификатор теста."];
        if (errors.Count > 0) return Invalid(errors);
        var filter = testId is { } id ? TestId.Create(id) : null;
        from = from?.ToUniversalTime();
        to = to?.ToUniversalTime();
        return http.GetUserCtx() switch {
            TeacherUserCtx teacher => ApiSuccess.Items(await store.List(teacher.UserId, true, null, filter, from, to, ct)),
            StudentUserCtx student => ApiSuccess.Items(await store.List(student.UserId, false, student.GroupId, filter, from, to, ct)),
            UnauthenticatedUserCtx unauthenticated => ApiError.Result(unauthenticated.Error)
        };
    }

    private static async Task<IResult> Get(Guid sessionId, HttpContext http, ISessions store, CancellationToken ct) {
        if (sessionId == Guid.Empty) return ApiError.Result(SessionErrors.NotFound);
        var id = SessionId.Create(sessionId);
        return http.GetUserCtx() switch {
            TeacherUserCtx teacher => Render(await store.Find(id, teacher.UserId, true, null, ct)),
            StudentUserCtx student => Render(await store.Find(id, student.UserId, false, student.GroupId, ct)),
            UnauthenticatedUserCtx unauthenticated => ApiError.Result(unauthenticated.Error)
        };
    }

    private static async Task<IResult> Create(CreateSessionInput input, HttpContext http, ISessions store,
        TestStorageClient storage, ParticipantDirectory directory, TimeProvider time, CancellationToken ct) {
        if (http.GetUserCtx() is not TeacherUserCtx teacher) return TeacherRequired();
        var errors = Validate(input.Name, input.Start, input.End, input.GroupIds, input.StudentIds,
            input.MaxAttempts, true, out var groups);
        if (input.TestId == Guid.Empty) errors["testId"] = ["Выберите опубликованный тест."];
        if (input.Start is not null && input.End is not null &&
            !SessionTimes.IsChronological(input.Start, input.End, time.GetUtcNow()))
            errors["end"] = ["Завершение должно быть позже начала и текущего времени."];
        if (errors.Count > 0) return Invalid(errors);

        if (await directory.Validate(groups, input.StudentIds, ct) is Err invalid) return ApiError.Result(invalid);
        var testId = TestId.Create(input.TestId);
        async Task<SessionTest?> GetTest() {
            var test = await storage.GetSettings(testId, ct);
            return test is null || test.Archived ? null : new SessionTest(test.Name, test.Settings);
        }
        var command = new NewSession(testId, input.Name!.Trim(), groups ?? [],
            NormalizeStudents(input.StudentIds) ?? [], Utc(input.Start)!, Utc(input.End)!, input.MaxAttempts,
            input.MonitoringEnabled, input.ObfuscationEnabled, input.BlockSuspiciousActions);
        try {
            return await store.Create(command, teacher.UserId, GetTest, ct) switch {
                Ok<SessionDetails>(var created) => ApiSuccess.Created($"/sessions/{created.SessionId}", created),
                Err error => ApiError.Result(error)
            };
        }
        catch (Exception exception) when ((exception is HttpRequestException or TaskCanceledException) && !ct.IsCancellationRequested) {
            return ApiError.Result(SessionErrors.CatalogUnavailable);
        }
    }

    private static async Task<IResult> Patch(Guid sessionId, UpdateSessionInput input, HttpContext http, ISessions store,
        ParticipantDirectory directory, CancellationToken ct) {
        if (http.GetUserCtx() is not TeacherUserCtx teacher) return TeacherRequired();
        if (sessionId == Guid.Empty) return ApiError.Result(SessionErrors.NotFound);
        var errors = Validate(input.Name, input.Start, input.End, input.GroupIds, input.StudentIds,
            input.MaxAttempts, false, out var groups);
        if (errors.Count > 0) return Invalid(errors);
        if (await directory.Validate(groups, input.StudentIds, ct) is Err invalid) return ApiError.Result(invalid);
        var changes = new SessionChanges(input.Name?.Trim(), groups, NormalizeStudents(input.StudentIds),
            Utc(input.Start), Utc(input.End), input.AttemptLimit, input.MonitoringEnabled, input.ObfuscationEnabled, input.BlockSuspiciousActions);
        return Render(await store.Update(SessionId.Create(sessionId), teacher.UserId, changes, ct));
    }

    private static async Task<IResult> Command(Guid sessionId, SessionCommand command, HttpContext http,
        ISessions store, CancellationToken ct) {
        if (http.GetUserCtx() is not TeacherUserCtx teacher) return TeacherRequired();
        if (sessionId == Guid.Empty) return ApiError.Result(SessionErrors.NotFound);
        return Render(await store.Command(SessionId.Create(sessionId), teacher.UserId, command, ct));
    }

    private static IResult Render(ErrOr<SessionDetails> result) => result switch {
        Ok<SessionDetails> ok => ApiSuccess.Ok(ok.Value),
        Err error => ApiError.Result(error)
    };

    private static Dictionary<string, string[]> Validate(string? name, SessionTime? start, SessionTime? end,
        string[]? groupIds, Guid[]? studentIds, int? maxAttempts, bool creating, out string[]? groups) {
        var errors = SessionErrors.ValidateAssignment(creating ? groupIds ?? [] : groupIds,
            creating ? studentIds ?? [] : studentIds, maxAttempts);
        if ((creating || name != null) && (string.IsNullOrWhiteSpace(name) || name.Length > 200 || name.Contains('\0')))
            errors["name"] = ["Укажите название от 1 до 200 символов."];
        if (start is null ? creating : !SessionTimes.IsValid(start)) errors["start"] = ["Проверьте время начала."];
        if (end is null ? creating : !SessionTimes.IsValid(end)) errors["end"] = ["Проверьте время завершения."];
        if (!TryGroups(groupIds, out groups)) errors["groupIds"] = ["Проверьте коды групп."];
        if (!ValidStudents(studentIds)) errors["studentIds"] = ["Проверьте список студентов."];
        return errors;
    }
    private static bool ValidStudents(Guid[]? ids) => ids is null || (ids.Length <= 15000 && !ids.Contains(Guid.Empty));
    private static Guid[]? NormalizeStudents(Guid[]? ids) => ids?.Distinct().Order().ToArray();
    private static bool TryGroups(string[]? ids, out string[]? valid) {
        valid = null;
        if (ids is null) return true;
        if (ids.Length > 500) return false;
        var groups = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var id in ids) {
            if (!GroupId.TryCreate(id, out var group)) return false;
            groups.Add(group.Value);
        }
        valid = groups.ToArray();
        return true;
    }

    private static SessionTime? Utc(SessionTime? time) => time is null ? null : time with { At = time.At?.ToUniversalTime() };
    private static IResult Invalid(Dictionary<string, string[]> fields) =>
        ApiError.Result(SessionErrors.Invalid(fields));
    private static IResult TeacherRequired() =>
        ApiError.Result(new Err(ErrKind.Unauthenticated, "unauthenticated", "Требуется вход в систему."));
}