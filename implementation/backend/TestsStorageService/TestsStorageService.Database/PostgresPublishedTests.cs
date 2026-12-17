using Dapper;
using Npgsql;
using Shared.Domain.Errors;
using Shared.Domain.Ids;
using Shared.Domain.Serialization;
using Shared.Domain.Tests.Rules;
using Shared.Domain.Tests;
using Shared.Infrastructure.Postgres;
using Shared.IntegrationEvents;
using TestsStorageService.Core;

namespace TestsStorageService.Database;

internal sealed class PostgresPublishedTests(PlatformDatabase store, TimeProvider time) : IPublishedTests, ITestPublicationStore
{
    private sealed record VersionRow(Guid TestVersionId, Guid AuthorId, DateTimeOffset PublishedAt, bool Archived,
        int GeneratorVersion, string Content);
    private sealed record BankRow(Guid TestVersionId, string TestName, string Question);
    private sealed record TestCardRow(Guid TestVersionId, Guid AuthorId, string Name,
        DateTimeOffset PublishedAt, DateTimeOffset? ArchivedAt, string Settings, string? Cover,
        int BankQuestionCount, int VariantQuestionCount);

    public async Task<IReadOnlyList<TestCard>> List(bool archived, CancellationToken ct) {
        await using var db = await store.Open(ct);
        var rows = await db.QueryAsync<TestCardRow>(new CommandDefinition("""
            SELECT test_version_id,author_id,content->>'name' AS name,
                   published_at, archived_at, (content->'settings')::text AS settings,
                   NULLIF(content->'cover', 'null')::text AS cover,
                   jsonb_array_length(content->'questions') AS bank_question_count,
                   jsonb_array_length(content->'structure') AS variant_question_count
            FROM published_tests WHERE deleted_at IS NULL AND (archived_at IS NOT NULL)=@Archived
            ORDER BY published_at DESC,test_version_id
            """, new { Archived = archived }, cancellationToken: ct));
        return rows.Select(row => {
            var settings = AppJson.Read<TestSettings>(row.Settings);
            return new TestCard(TestId.Create(row.TestVersionId), row.AuthorId, row.Name,
                row.PublishedAt, row.ArchivedAt.HasValue, settings.Navigation, settings.AllowAnswerEditing, settings.QuestionOrder,
                settings.Navigation == NavigationMode.SharedAndControlled ? null : settings.AttemptDurationSeconds,
                row.ArchivedAt, row.Cover is null ? null : AppJson.Read<TestCover>(row.Cover),
                row.BankQuestionCount, row.VariantQuestionCount);
        }).ToArray();
    }

    public async Task<ErrOr<TestDetails>> Find(TestId testId, CancellationToken ct) {
        var row = await Read(testId, ct);
        if (row is null) return PublishedTestErrors.NotFound;
        return new Ok<TestDetails>(new(testId, row.AuthorId, row.PublishedAt, row.Archived,
            PublicationRules.ReadStored(row.Content, true)));
    }

    public Task<ErrOrNothing> SetArchived(TestId testId, UserId author, bool archived, Func<Task<bool>> hasSessions,
        CancellationToken ct) => ChangeState(testId, author, archived, false, hasSessions, ct);

    public Task<ErrOrNothing> Delete(TestId testId, UserId author, Func<Task<bool>> hasSessions,
        CancellationToken ct) => ChangeState(testId, author, true, true, hasSessions, ct);

    private async Task<ErrOrNothing> ChangeState(TestId testId, UserId author, bool archived, bool delete,
        Func<Task<bool>> hasSessions, CancellationToken ct) {
        await using var db = await store.Open(ct);
        await using var tx = await db.BeginTransactionAsync(ct);
        await TestVersionLock.Acquire(db, tx, testId, ct);
        var count = await db.ExecuteAsync(new CommandDefinition("""
            UPDATE published_tests SET archived_at=CASE WHEN @Archived THEN coalesce(archived_at,@Now) ELSE NULL END,
                deleted_at=CASE WHEN @Delete THEN @Now ELSE NULL END
            WHERE test_version_id=@Id AND author_id=@Author AND deleted_at IS NULL
                AND (NOT @Delete OR archived_at IS NOT NULL)
            """, new {
            Id = testId.Value,
            Author = author.Value,
            Archived = archived,
            Delete = delete,
            Now = time.GetUtcNow()
        }, tx, cancellationToken: ct));
        if (count == 0) return PublishedTestErrors.NotFound;
        if (archived && await hasSessions())
            return new Err(ErrKind.Conflict, "test_has_sessions",
                "У теста есть незавершённые сессии. Сначала отмените предстоящие сессии и завершите активные.");
        await tx.CommitAsync(ct);
        return new Ok();
    }

    public async Task<IReadOnlyList<BankQuestion>> SearchBank(string? search, int offset, int limit, CancellationToken ct) {
        await using var db = await store.Open(ct);
        var rows = await db.QueryAsync<BankRow>(new CommandDefinition("""
            SELECT test_version_id,content->>'name' AS test_name,q.value::text AS question
            FROM published_tests CROSS JOIN LATERAL jsonb_array_elements(content->'questions') WITH ORDINALITY AS q(value, ord)
            WHERE archived_at IS NULL AND (strpos(lower(q.value->>'content'), lower(@Search))>0 OR
                  strpos(lower(content->>'name'), lower(@Search))>0 OR
                  strpos(lower(q.value->>'contentItems'), lower(@Search))>0)
            ORDER BY published_at DESC,test_version_id,q.ord LIMIT @Limit OFFSET @Offset
            """, new { Search = search?.Trim() ?? "", Limit = limit, Offset = offset }, cancellationToken: ct));
        return rows.Select(row => {
            var question = AppJson.Read<Question>(row.Question);
            ContentRules.RequireValid(question.ContentItems, true);
            return new BankQuestion(TestId.Create(row.TestVersionId), row.TestName, question with {
                BankSource = new(row.TestVersionId, question.QuestionId)
            });
        }).ToArray();
    }

    public async Task<ErrOr<GeneratedVariants>> Variants(TestId testId, Guid batchId, int count, CancellationToken ct) {
        Dictionary<string, string[]> errors = [];
        if (batchId == Guid.Empty) errors["batchId"] = ["Укажите идентификатор набора вариантов."];
        if (count is < 1 or > 100) errors["count"] = ["Укажите от 1 до 100 вариантов."];
        if (errors.Count > 0)
            return new Err(ErrKind.Validation, "invalid_variant_batch", "Проверьте параметры набора вариантов.", errors);
        var row = await Read(testId, ct);
        if (row is null) return PublishedTestErrors.NotFound;
        var test = PublicationRules.ReadStored(row.Content, true);
        return new Ok<GeneratedVariants>(new(test.Name!, test.Settings!,
            VariantGenerator.Generate(testId, batchId, count, test, row.GeneratorVersion)));
    }

    public async Task<ErrOrNothing> Apply(NpgsqlConnection db, NpgsqlTransaction tx, TestPublicationRequested e, CancellationToken ct) {
        var content = PublicationRules.Normalize(e.Content);
        if (PublicationRules.Check(content) is Err error) return error;
        var id = Guid.NewGuid();
        var now = time.GetUtcNow();
        var storedId = await db.QuerySingleOrDefaultAsync<Guid?>(new CommandDefinition("""
            INSERT INTO published_tests(test_version_id,publication_id,draft_id,author_id,published_at,generator_version,content)
            VALUES(@Id,@PublicationId,@DraftId,@AuthorId,@Now,@GeneratorVersion,CAST(@Json AS jsonb))
            ON CONFLICT(publication_id) DO NOTHING RETURNING test_version_id
            """, new {
            Id = id,
            e.PublicationId,
            DraftId = e.DraftTestId.Value,
            e.AuthorId,
            Now = now,
            GeneratorVersion = VariantGenerator.CurrentVersion,
            Json = AppJson.Write(content)
        }, tx, cancellationToken: ct));
        if (storedId.HasValue) {
            // Kafka orders requests by draft. Archived and deleted versions still count as earlier publications.
            var first = !await db.ExecuteScalarAsync<bool>(new CommandDefinition("""
                SELECT EXISTS (SELECT 1 FROM published_tests WHERE draft_id=@Draft AND test_version_id<>@Id)
                """, new { Draft = e.DraftTestId.Value, Id = id }, tx, cancellationToken: ct));
            var sources = content.Questions!.Select(q => q.BankSource).OfType<BankSource>().ToArray();
            var fromBank = 0;
            if (first && sources.Length > 0) {
                // Check the source against an immutable publication. Edited questions keep their provenance.
                fromBank = await db.ExecuteScalarAsync<int>(new CommandDefinition("""
                    SELECT count(*)::int FROM unnest(@Tests, @Questions) AS src(test_id, question_id)
                    JOIN published_tests p ON p.test_version_id=src.test_id
                    WHERE EXISTS (SELECT FROM jsonb_array_elements(p.content->'questions') q
                                  WHERE q->>'questionId'=src.question_id::text)
                    """, new {
                    Tests = sources.Select(x => x.TestId).ToArray(),
                    Questions = sources.Select(x => x.QuestionId).ToArray()
                }, tx, cancellationToken: ct));
            }
            await Outbox.Add(db, tx, TopicNames.TestCreated, id,
                new TestCreated(TestId.Create(id), e.PublicationId, e.DraftTestId, e.AuthorId, content.Name!, now, content.Settings!,
                    e.DraftCreatedAt, first ? content.Questions!.Length : null, first ? fromBank : null), ct);
        }
        return new Ok();
    }

    private async Task<VersionRow?> Read(TestId testId, CancellationToken ct) {
        await using var db = await store.Open(ct);
        return await db.QuerySingleOrDefaultAsync<VersionRow>(new CommandDefinition("""
            SELECT test_version_id,author_id,published_at,(archived_at IS NOT NULL) AS archived,generator_version,content::text
            FROM published_tests WHERE test_version_id=@Id AND deleted_at IS NULL
            """, new { Id = testId.Value }, cancellationToken: ct));
    }
}