using Shared.Auth;
using Shared.Domain.Errors;
using Shared.Domain.Ids;
using Shared.Domain.Users;
using Shared.WebApplication.Results;
using Shared.WebApplication.TestStorage;
using TestsStorageService.Core;

namespace TestsStorageService.Application;

internal static class PublishedTestEndpoints
{
    internal static void MapPublishedTests(this WebApplication app) {
        var tests = app.MapGroup("/tests").RequireAuthorization("Teacher");
        tests.MapGet("", async (bool? archived, IPublishedTests store, CancellationToken ct) =>
            ApiSuccess.Items(await store.List(archived == true, ct)));
        tests.MapGet("/{testId:guid}", GetTest);
        tests.MapPut("/{testId:guid}/archived", SetArchived);
        tests.MapDelete("/{testId:guid}", (Guid testId, HttpContext http, IPublishedTests store,
            IHttpClientFactory clients, CancellationToken ct) => ChangeState(testId, null, http, store, clients, ct));
        app.MapGet("/question-bank", SearchBank).RequireAuthorization("Teacher");

        var internalTests = app.MapGroup("/internal/tests/{testId:guid}");
        internalTests.MapGet("/settings", GetSettings);
        internalTests.MapPost("/variants", GenerateVariants);
    }

    private static async Task<IResult> GetTest(Guid testId, IPublishedTests store, CancellationToken ct) {
        if (testId == Guid.Empty) return ApiError.Result(PublishedTestErrors.NotFound);
        return await store.Find(TestId.Create(testId), ct) switch {
            Ok<TestDetails> ok => ApiSuccess.Ok(ok.Value),
            Err error => ApiError.Result(error)
        };
    }

    private static Task<IResult> SetArchived(Guid testId, ArchiveRequest request, HttpContext http,
        IPublishedTests store, IHttpClientFactory clients, CancellationToken ct) =>
        request.Archived is null
            ? Task.FromResult(ApiError.Result(Err.Field("archived_required", "archived", "Укажите состояние архива.")))
            : ChangeState(testId, request.Archived, http, store, clients, ct);

    private static async Task<IResult> ChangeState(Guid testId, bool? archived, HttpContext http,
        IPublishedTests store, IHttpClientFactory clients, CancellationToken ct) {
        if (http.GetUserCtx() is not TeacherUserCtx teacher)
            return ApiError.Result(new Err(ErrKind.Unauthenticated, "unauthenticated", "Требуется вход в систему."));
        if (testId == Guid.Empty) return ApiError.Result(PublishedTestErrors.NotFound);
        var id = TestId.Create(testId);
        async Task<bool> HasSessions() {
            using var client = clients.CreateClient("sessions");
            return await client.GetFromJsonAsync<bool>($"/internal/tests/{testId}/has-open-sessions", ct);
        }
        try {
            var result = archived is bool state
                ? await store.SetArchived(id, teacher.UserId, state, HasSessions, ct)
                : await store.Delete(id, teacher.UserId, HasSessions, ct);
            return result switch {
                Ok => ApiSuccess.Ok(new { archived, deleted = archived is null }),
                Err error => ApiError.Result(error)
            };
        }
        catch (Exception ex) when ((ex is HttpRequestException or TaskCanceledException) && !ct.IsCancellationRequested) {
            return ApiError.Result(new Err(ErrKind.Unavailable, "sessions_unavailable",
                "Не удалось проверить сессии. Попробуйте ещё раз."));
        }
    }

    private static async Task<IResult> SearchBank(string? q, int? offset, int? limit, IPublishedTests store, CancellationToken ct) {
        Dictionary<string, string[]> errors = [];
        if (offset is < 0) errors["offset"] = ["Укажите неотрицательное смещение."];
        if (limit is < 1 or > 200) errors["limit"] = ["Укажите размер страницы от 1 до 200."];
        if (q?.Length > 200 || q?.Contains('\0') == true) errors["q"] = ["Укажите запрос длиной до 200 символов."];
        if (errors.Count > 0)
            return ApiError.Result(new Err(ErrKind.Validation, "invalid_search", "Проверьте параметры поиска.", errors));
        return ApiSuccess.Items(await store.SearchBank(q, offset ?? 0, limit ?? 100, ct));
    }

    private static async Task<IResult> GetSettings(Guid testId, HttpContext http, IConfiguration config,
        IPublishedTests store, CancellationToken ct) {
        if (!http.HasInternalAccess(config)) return Denied();
        if (testId == Guid.Empty) return ApiError.Result(PublishedTestErrors.NotFound);
        return await store.Find(TestId.Create(testId), ct) switch {
            Ok<TestDetails>(var test) => Results.Ok(new PublishedTestSummary(true, test.TestId, test.Content.Name!,
                test.Content.Settings!, test.Archived)),
            Err error => ApiError.Result(error)
        };
    }

    private static async Task<IResult> GenerateVariants(Guid testId, VariantBatchRequest batch,
        HttpContext http, IConfiguration config, IPublishedTests store, CancellationToken ct) {
        if (!http.HasInternalAccess(config)) return Denied();
        if (testId == Guid.Empty) return ApiError.Result(PublishedTestErrors.NotFound);
        return await store.Variants(TestId.Create(testId), batch.BatchId, batch.Count, ct) switch {
            Ok<GeneratedVariants>(var generated) => Results.Ok(new VariantBatchResponse(true, generated.TestName,
                generated.Settings, generated.Variants)),
            Err error => ApiError.Result(error)
        };
    }

    private static IResult Denied() => ApiError.Result(new Err(ErrKind.Forbidden, "internal_only", "Служебный маршрут."));
}