using Shared.Auth;
using Shared.Domain.Errors;
using Shared.Domain.Ids;
using Shared.Domain.Serialization;
using Shared.Domain.Tests;
using Shared.Domain.Users;
using Shared.Infrastructure.Kafka;
using Shared.Infrastructure.Postgres;
using Shared.IntegrationEvents;
using Shared.WebApplication.Results;
using Shared.WebApplication.TestStorage;
using Shared.WebApplication;
using TestTakingService.Core;

namespace TestTakingService.Application;

internal static class RuntimeEndpoints
{
    private sealed record MoveQuestion(int? Position);
    private sealed record AcceptAnswers(bool? Accepting);
    private sealed record AdmissionRequest(string? Code, Guid? SessionId);

    private sealed record PilotChoice(bool Pilot);

    internal static void MapRuntime(this WebApplication app) {
        var metrics = app.MapGroup("/metrics").RequireAuthorization("Teacher");
        metrics.MapGet("", async (HttpContext http, IRuntimeQueries source, CancellationToken ct) =>
            http.GetUserCtx() is TeacherUserCtx teacher
                ? ApiSuccess.Items(await source.SubmissionMetrics(teacher.UserId, ct))
                : ApiError.Result(RuntimeErrors.AdmissionRequired));
        metrics.MapPut("/{sessionId:guid}", async (Guid sessionId, PilotChoice input, HttpContext http,
            IRuntimeQueries source, CancellationToken ct) =>
            http.GetUserCtx() is TeacherUserCtx teacher &&
                await source.SetSubmissionPilot(teacher.UserId, sessionId, input.Pilot, ct)
            ? ApiSuccess.Ok(input)
            : ApiError.Result(RuntimeErrors.NotFound));
        app.MapGet("/session-activity", async (Guid? testId, HttpContext http, IRuntimeQueries source, CancellationToken ct) =>
            http.GetUserCtx() is TeacherUserCtx teacher
                ? ApiSuccess.Items(await source.Activity(teacher.UserId, testId, ct))
                : ApiError.Result(RuntimeErrors.AdmissionRequired)).RequireAuthorization("Teacher");
        app.MapPost("/admissions", Admit).RequireAuthorization("Student");
        var sessions = app.MapGroup("/sessions/{sessionId:guid}").RequireAuthorization();
        sessions.MapGet("/runtime", Runtime);
        sessions.MapGet("/events", SseEndpoint.Stream);
        var commands = sessions.MapGroup("").RequireAuthorization("Teacher");
        commands.MapGet("/timeline", async (Guid sessionId, Guid? attemptId, DateTimeOffset? after, int? known, HttpContext http,
            IRuntimeQueries source, CancellationToken ct) => {
            if (http.GetUserCtx() is not TeacherUserCtx teacher) return ApiError.Result(RuntimeErrors.NotFound);
            return await source.Timeline(sessionId, teacher.UserId, attemptId, ct, after, known) switch {
                Ok<IReadOnlyList<TimelineEntry>> list when after.HasValue => ApiSuccess.Ok(new {
                    items = list.Value, delta = list.Value.Count == 0 || list.Value[0].At > after.Value
                }),
                Ok<IReadOnlyList<TimelineEntry>> list => ApiSuccess.Items(list.Value),
                Err error => ApiError.Result(error)
            };
        });
        commands.MapPost("/runs", (Guid sessionId, HttpContext http, IRuntimeCommands store, CancellationToken ct) =>
            Change(sessionId, new(RunAction.Start, RequestKey: ReadKey(http)), http, store, ct));
        commands.MapPost("/runs/{runId:guid}/finish", (Guid sessionId, Guid runId, HttpContext http,
            IRuntimeCommands store, CancellationToken ct) => Change(sessionId, new(RunAction.Finish, runId), http, store, ct));
        commands.MapPut("/current-question", (Guid sessionId, MoveQuestion command, HttpContext http,
            IRuntimeCommands store, CancellationToken ct) =>
            Change(sessionId, new(RunAction.Question, Position: command.Position), http, store, ct));
        commands.MapPut("/answers-acceptance", (Guid sessionId, AcceptAnswers command, HttpContext http,
            IRuntimeCommands store, CancellationToken ct) =>
            Change(sessionId, new(RunAction.AcceptAnswers, Accepting: command.Accepting), http, store, ct));
        commands.MapPost("/reveal-current-answer", (Guid sessionId, HttpContext http, IRuntimeCommands store, CancellationToken ct) =>
            Change(sessionId, new(RunAction.Reveal), http, store, ct));
        commands.MapPost("/pause", (Guid sessionId, HttpContext http, IRuntimeCommands store, CancellationToken ct) =>
            Change(sessionId, new(RunAction.Pause), http, store, ct));
        commands.MapPost("/resume", (Guid sessionId, HttpContext http, IRuntimeCommands store, CancellationToken ct) =>
            Change(sessionId, new(RunAction.Resume), http, store, ct));
    }

    private static async Task<IResult> Runtime(Guid sessionId, HttpContext http, IRuntimeQueries source, CancellationToken ct) =>
        http.GetUserCtx() switch {
            TeacherUserCtx teacher => Render(await source.GetRuntime(sessionId, teacher.UserId, true, ct)),
            StudentUserCtx student => Render(await source.GetRuntime(sessionId, student.UserId, false, ct,
                omitQuestion: AttemptEndpoints.Requested(http) != Delivery.Plain)),
            UnauthenticatedUserCtx missing => ApiError.Result(missing.Error)
        };

    private static async Task<IResult> Admit(AdmissionRequest request, HttpContext http,
        IRuntimeCommands store, CancellationToken ct) {
        if (http.GetUserCtx() is not StudentUserCtx student) return ApiError.Result(RuntimeErrors.AdmissionRequired);
        var result = await store.Admit(student.UserId, request.Code, request.SessionId, ct);
        return result switch {
            Ok<Guid> admitted => ApiSuccess.Ok(new { sessionId = admitted.Value }),
            Err error => ApiError.Result(error)
        };
    }

    private static async Task<IResult> Change(Guid session, RunInstruction instruction, HttpContext http, IRuntimeCommands store,
        CancellationToken ct) {
        if (!ValidKey(instruction.RequestKey)) return ApiError.Result(RuntimeErrors.InvalidKey);
        if (http.GetUserCtx() is not TeacherUserCtx teacher) return ApiError.Result(RuntimeErrors.NotFound);
        return Render(await store.ChangeRun(session, teacher.UserId, instruction, ct));
    }

    internal static string? ReadKey(HttpContext http) =>
        http.Request.Headers.TryGetValue("Idempotency-Key", out var value) ? value.ToString() : null;

    internal static bool ValidKey(string? key) => key is null ||
        (key.Length is >= 1 and <= 128 && key.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_' or '.'));

    private static IResult Render(ErrOr<RuntimeView> result) => result switch {
        Ok<RuntimeView> view => ApiSuccess.Ok(view.Value),
        Err error => ApiError.Result(error)
    };
}