using System.Text.Json;
using Minio;
using Shared.Auth;
using Shared.Domain.Errors;
using Shared.Domain.Ids;
using Shared.Domain.Serialization;
using Shared.Domain.Tests;
using Shared.Domain.Tests.Rules;
using Shared.Domain.Users;
using Shared.Infrastructure.Kafka;
using Shared.Infrastructure.Postgres;
using Shared.IntegrationEvents;
using Shared.WebApplication.Attachments;
using Shared.WebApplication.Results;
using Shared.WebApplication.TestStorage;
using Shared.WebApplication;
using TestTakingService.Core;

namespace TestTakingService.Application;

internal static class AttemptEndpoints
{
    private sealed record StartRequest(Guid SessionId);
    private sealed record AnswerRequest(JsonElement Answer);
    private sealed record PositionRequest(int? Position);

    internal static void MapAttempts(this WebApplication app) {
        app.MapGet("/internal/attempts/{attemptId:guid}/monitoring", GetWindow);
        var attempts = app.MapGroup("/attempts").RequireAuthorization("Student");
        attempts.AddEndpointFilter(async (context, next) => {
            context.HttpContext.Response.Headers.CacheControl = "private, no-store";
            return await next(context);
        });
        attempts.MapPost("/start", Start);
        attempts.MapGet("/{attemptId:guid}", Get);
        attempts.MapGet("/{attemptId:guid}/attachments/{objectKey:guid}", GetAttachment);
        attempts.MapPut("/{attemptId:guid}/answers/{questionId:guid}", Save);
        attempts.MapPut("/{attemptId:guid}/position", Move);
        attempts.MapPost("/{attemptId:guid}/submit", Submit);
    }

    private static async Task<IResult> GetWindow(Guid attemptId, Guid studentId, Guid sessionId, bool? includeQuestions, HttpContext http,
        IConfiguration config, IAttempts store, CancellationToken ct) {
        if (!http.HasInternalAccess(config))
            return ApiError.Result(403, "internal_only", "Служебный маршрут.");
        if (attemptId == Guid.Empty || studentId == Guid.Empty) return ApiError.Result(RuntimeErrors.NotFound);
        var window = await store.GetMonitoringWindow(AttemptId.Create(attemptId), UserId.Create(studentId), sessionId, ct, includeQuestions ?? true);
        return window is null ? ApiError.Result(RuntimeErrors.NotFound) : ApiSuccess.Ok(window);
    }

    private static async Task<IResult> Start(StartRequest request, HttpContext http, IAttempts store, PlatformTokens tokens,
        CancellationToken ct) {
        var key = RuntimeEndpoints.ReadKey(http);
        if (!RuntimeEndpoints.ValidKey(key))
            return ApiError.Result(RuntimeErrors.InvalidKey);
        if (request.SessionId == Guid.Empty) return ApiError.Result(RuntimeErrors.NotFound);
        if (http.GetUserCtx() is not StudentUserCtx student) return ApiError.Result(RuntimeErrors.NotFound);
        return Render(await store.Start(request.SessionId, student.UserId, key, ct, Requested(http)), student.UserId, tokens, true);
    }

    private static async Task<IResult> Get(Guid attemptId, HttpContext http, IAttempts store, PlatformTokens tokens, CancellationToken ct) {
        if (attemptId == Guid.Empty) return ApiError.Result(RuntimeErrors.NotFound);
        if (http.GetUserCtx() is not StudentUserCtx student) return ApiError.Result(RuntimeErrors.NotFound);
        return Render(await store.GetReview(AttemptId.Create(attemptId), student.UserId, ct, Requested(http)),
            student.UserId, tokens, true, true);
    }

    private static async Task<IResult> GetAttachment(Guid attemptId, Guid objectKey, HttpContext http, IAttempts store,
        IMinioClient storage, CancellationToken ct) {
        if (attemptId == Guid.Empty || http.GetUserCtx() is not StudentUserCtx student)
            return ApiError.Result(RuntimeErrors.NotFound);
        var attempt = await store.GetReview(AttemptId.Create(attemptId), student.UserId, ct);
        if (attempt is not Ok<AttemptView> view)
            return ApiError.Result(attempt is Err error ? error : RuntimeErrors.NotFound);
        var file = view.Value.Questions.SelectMany(q => (q.ContentItems ?? [])
                .Concat(ContentRules.Blocks(q.AnswerPresentation))).OfType<AttachmentItem>()
            .Select(item => item.Data.File).FirstOrDefault(f => f?.ObjectKey == objectKey);
        return file is null ? ApiError.Result(404, "attachment_not_found", "Вложение не найдено.")
            : await storage.Download(http, file, ct);
    }

    private static async Task<IResult> Save(Guid attemptId, Guid questionId, AnswerRequest request, HttpContext http,
        IAttempts store, PlatformTokens tokens, CancellationToken ct) {
        if (attemptId == Guid.Empty) return ApiError.Result(RuntimeErrors.NotFound);
        if (http.GetUserCtx() is not StudentUserCtx student) return ApiError.Result(RuntimeErrors.NotFound);
        var result = await store.Save(AttemptId.Create(attemptId), questionId, student.UserId, request.Answer, ct);
        if (Requested(http) != Delivery.Plain && result is Ok<AttemptView> accepted) {
            var view = accepted.Value;
            // Renew only after a successful authenticated write. Idle clients can still read their attempt.
            var renew = http.Request.Query["renewMonitoring"] == "true" && view.CanMonitor && view.MonitoringEnabled;
            var monitoringToken = renew ? tokens.IssueMonitoring(view.AttemptId, view.SessionId, student.UserId.Value) : null;
            return ApiSuccess.Ok(new { view.AnsweredCount, view.AnsweredPositions, view.ServerTime, monitoringToken });
        }
        return Render(result, student.UserId, tokens);
    }

    private static async Task<IResult> Move(Guid attemptId, PositionRequest request, HttpContext http, IAttempts store,
        PlatformTokens tokens, CancellationToken ct) {
        if (attemptId == Guid.Empty) return ApiError.Result(RuntimeErrors.NotFound);
        if (request.Position is not int position) return ApiError.Result(RuntimeErrors.InvalidPosition);
        if (http.GetUserCtx() is not StudentUserCtx student) return ApiError.Result(RuntimeErrors.NotFound);
        var delivery = Requested(http) == Delivery.Plain ? Delivery.Plain : Delivery.Key;
        return Render(await store.Move(AttemptId.Create(attemptId), student.UserId, position, ct, delivery), student.UserId, tokens);
    }

    private static async Task<IResult> Submit(Guid attemptId, HttpContext http, IAttempts store, PlatformTokens tokens, CancellationToken ct) {
        if (attemptId == Guid.Empty) return ApiError.Result(RuntimeErrors.NotFound);
        if (http.GetUserCtx() is not StudentUserCtx student) return ApiError.Result(RuntimeErrors.NotFound);
        return Render(await store.Submit(AttemptId.Create(attemptId), student.UserId, ct), student.UserId, tokens);
    }

    internal static Delivery Requested(HttpContext http) =>
        http.Request.Query["preload"] != "true" ? Delivery.Plain :
        http.Request.Query["cached"] == "true" ? Delivery.Key : Delivery.Preload;

    private static IResult Render(ErrOr<AttemptView> result, UserId student, PlatformTokens tokens, bool issueToken = false,
        bool allowBuffered = false) =>
        result switch {
            Err error => ApiError.Result(error),
            Ok<AttemptView> success => ApiSuccess.Ok(Deliver(success.Value, student, tokens, issueToken, allowBuffered))
        };

    private static AttemptView Deliver(AttemptView attempt, UserId student, PlatformTokens tokens, bool issueToken,
        bool allowBuffered) {
        var buffered = allowBuffered && attempt.FinishedAt is { } finished &&
            attempt.ServerTime >= finished && attempt.ServerTime < finished.AddSeconds(15);
        var monitor = issueToken && attempt.MonitoringEnabled && (attempt.CanMonitor || buffered);
        return attempt with {
            MonitoringToken = monitor ? tokens.IssueMonitoring(attempt.AttemptId, attempt.SessionId, student.Value) : null,
            Questions = attempt.ObfuscationEnabled && attempt.FinishedAt is null
                ? attempt.Questions.Select(QuestionObfuscation.Encode).ToArray() : attempt.Questions
        };
    }
}