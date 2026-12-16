using System.Text.Json;
using Shared.Auth;
using Shared.Domain.Tests.Rules;
using Shared.Domain.Errors;
using Shared.Domain.Ids;
using Shared.Domain.Tests;
using Shared.Domain.Users;
using Shared.WebApplication.Results;
using TestsCreationService.Core;

namespace TestsCreationService.Application;

internal static class DraftEndpoints
{
    internal static void MapDrafts(this WebApplication app) {
        var routes = app.MapGroup("/drafts").RequireAuthorization("Teacher");
        routes.MapGet("", ListDrafts);
        routes.MapPost("", CreateDraft);
        routes.MapDelete("/{draftTestId:guid}", DeleteDraft);
        routes.MapPost("/preview", Preview);
        routes.MapGet("/{draftTestId:guid}", GetDraft);
        routes.MapPut("/{draftTestId:guid}", SaveDraft);
        routes.MapPut("/{draftTestId:guid}/main", SaveMain);
        routes.MapPost("/{draftTestId:guid}/publish", PublishDraft);
    }

    private sealed record PreviewRequest(TestContent? Content, Guid Seed, Dictionary<Guid, JsonElement>? Answers);
    private sealed record CreateDraftRequest(string? Name);

    // Replaying the same snapshot and seed grades exactly the variant the teacher tried.
    // Preview never allocates a session, an attempt or a monitoring token.
    private static IResult Preview(PreviewRequest request, CancellationToken ct) {
        if (request.Content is null || request.Seed == Guid.Empty)
            return ApiError.Result(Err.Field("invalid_preview", "content", "Выберите тест для предпросмотра."));
        var content = PublicationRules.Normalize(request.Content);
        if (PublicationRules.Check(content) is Err error) return ApiError.Result(error);
        var variant = VariantGenerator.Generate(TestId.Create(request.Seed), request.Seed, 1, content)[0];
        if (request.Answers is not { } answers) return ApiSuccess.Items(variant.Questions.Select((q, position) =>
            new { q.QuestionId, position, q.Content, q.ContentItems, q.MaxScore, q.QuestionDurationSeconds, q.AnswerPresentation }).ToArray());

        var scores = new List<decimal?>();
        foreach (var q in variant.Questions) {
            ct.ThrowIfCancellationRequested();
            JsonElement? answer = answers.TryGetValue(q.QuestionId, out var value) ? value : null;
            if (answer.HasValue && !AnswerRules.IsValid(q.AnswerPresentation, answer.Value, complete: true))
                return ApiError.Result(Err.Field("invalid_answer", "answers", "Проверьте выбранные ответы."));
            scores.Add(QuestionScoring.InitialScore(new SubmittedQuestion(q.QuestionId, q.Content, q.MaxScore,
                q.AnswerPresentation, answer, q.GradingRule, q.ExpectedAnswer, q.Explanation)));
        }
        return ApiSuccess.Ok(new { scores });
    }

    private static async Task<IResult> ListDrafts(HttpContext http, IDrafts drafts, CancellationToken ct) =>
        http.GetUserCtx() is TeacherUserCtx teacher
            ? ApiSuccess.Items(await drafts.List(teacher.UserId, ct))
            : TeacherRequired();

    private static async Task<IResult> CreateDraft(CreateDraftRequest request, HttpContext http, IDrafts drafts, CancellationToken ct) {
        if (http.GetUserCtx() is not TeacherUserCtx teacher) return TeacherRequired();
        var name = request.Name?.Trim();
        if (string.IsNullOrWhiteSpace(name) || name.Length > 200)
            return ApiError.Result(Err.Field("invalid_draft_name", "name", "Укажите название от 1 до 200 символов."));
        var draftTestId = await drafts.Create(teacher.UserId, name, ct);
        return ApiSuccess.Created($"/drafts/{draftTestId.Value}", new { draftTestId });
    }

    private static async Task<IResult> DeleteDraft(Guid draftTestId, HttpContext http, IDrafts drafts, CancellationToken ct) {
        if (http.GetUserCtx() is not TeacherUserCtx teacher) return TeacherRequired();
        if (draftTestId == Guid.Empty) return ApiError.Result(DraftErrors.NotFound);
        return await drafts.Delete(DraftTestId.Create(draftTestId), teacher.UserId, ct) switch {
            Ok => ApiSuccess.Ok(new { }),
            Err error => ApiError.Result(error)
        };
    }

    private static async Task<IResult> GetDraft(Guid draftTestId, HttpContext http, IDrafts drafts, CancellationToken ct) {
        if (http.GetUserCtx() is not TeacherUserCtx teacher) return TeacherRequired();
        if (draftTestId == Guid.Empty) return ApiError.Result(DraftErrors.NotFound);
        return Render(await drafts.Find(DraftTestId.Create(draftTestId), teacher.UserId, ct));
    }

    private static async Task<IResult> SaveDraft(Guid draftTestId, int? revision, TestContent content, HttpContext http,
        IDrafts drafts, CancellationToken ct) {
        if (http.GetUserCtx() is not TeacherUserCtx teacher) return TeacherRequired();
        if (draftTestId == Guid.Empty) return ApiError.Result(DraftErrors.NotFound);
        if (revision is null or < 1) return ApiError.Result(DraftErrors.RevisionRequired);
        return Render(await drafts.Save(DraftTestId.Create(draftTestId), teacher.UserId, content, revision.Value, ct));
    }

    private static async Task<IResult> SaveMain(Guid draftTestId, DraftMain main, HttpContext http, IDrafts drafts, CancellationToken ct) {
        if (http.GetUserCtx() is not TeacherUserCtx teacher) return TeacherRequired();
        if (draftTestId == Guid.Empty) return ApiError.Result(DraftErrors.NotFound);
        if (main.Settings is null) return ApiError.Result(Err.Field("invalid_settings", "settings", "Заполните настройки теста."));
        return Render(await drafts.SaveMain(DraftTestId.Create(draftTestId), teacher.UserId, main, ct));
    }

    private static async Task<IResult> PublishDraft(Guid draftTestId, int? revision, HttpContext http, IDrafts drafts, CancellationToken ct) {
        if (http.GetUserCtx() is not TeacherUserCtx teacher) return TeacherRequired();
        if (draftTestId == Guid.Empty) return ApiError.Result(DraftErrors.NotFound);
        if (revision is null or < 1) return ApiError.Result(DraftErrors.RevisionRequired);
        return await drafts.Publish(DraftTestId.Create(draftTestId), teacher.UserId, revision.Value, ct) switch {
            Ok<Guid> ok => ApiSuccess.Ok(new { publicationId = ok.Value }),
            Err error => ApiError.Result(error)
        };
    }

    private static IResult Render(ErrOr<DraftDetails> result) => result switch {
        Ok<DraftDetails> ok => ApiSuccess.Ok(ok.Value),
        Err error => ApiError.Result(error)
    };

    private static IResult TeacherRequired() =>
        ApiError.Result(new Err(ErrKind.Unauthenticated, "unauthenticated", "Требуется вход в систему."));
}