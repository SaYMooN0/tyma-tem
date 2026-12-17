using Dapper;
using Npgsql;
using Shared.Domain.Errors;
using Shared.Domain.Ids;
using Shared.Domain.Serialization;
using Shared.Domain.Tests.Rules;
using Shared.Domain.Tests;
using Shared.Infrastructure.Postgres;
using Shared.IntegrationEvents;
using TestsCreationService.Core;

namespace TestsCreationService.Database;

internal sealed class PostgresDrafts(PlatformDatabase store, TimeProvider time) : IDrafts, IDraftPublicationProjection
{
    private sealed record CurrentRevision(int Revision, bool Unchanged);
    private sealed record DraftRow(Guid DraftId, int Revision, string Content, DateTimeOffset CreatedAt);
    private sealed record DraftCardRow(
        Guid DraftId,
        string? Name,
        DateTimeOffset CreatedAt,
        DateTimeOffset UpdatedAt,
        string? Cover,
        int BankQuestionCount,
        int VariantQuestionCount,
        string? Settings
    )
    {
        public DraftCard ToCard() {
            var settings = Settings is null ? new TestSettings() : AppJson.Read<TestSettings>(Settings);
            return new(DraftTestId.Create(DraftId), Name, CreatedAt, UpdatedAt,
                Cover is null ? null : AppJson.Read<TestCover>(Cover), BankQuestionCount, VariantQuestionCount,
                settings.Navigation, settings.Navigation == NavigationMode.SharedAndControlled ? null : settings.AttemptDurationSeconds);
        }
    }

    private sealed record PublicationRow(Guid PublicationId, int DraftRevision, DateTimeOffset RequestedAt, Guid? PublishedVersion)
    {
        public DraftPublication ToPublication() => new(PublicationId, DraftRevision, RequestedAt,
            PublishedVersion is { } testId ? TestId.Create(testId) : null);
    }

    public async Task<IReadOnlyList<DraftCard>> List(UserId author, CancellationToken ct) {
        await using var db = await store.Open(ct);
        var rows = await db.QueryAsync<DraftCardRow>(new CommandDefinition("""
            SELECT draft_id, content->>'name' AS name, created_at, updated_at,
                   NULLIF(content->'cover', 'null')::text AS cover,
                   COALESCE(jsonb_array_length(NULLIF(content->'questions', 'null')), 0) AS bank_question_count,
                   COALESCE(jsonb_array_length(NULLIF(content->'structure', 'null')), 0) AS variant_question_count,
                   NULLIF(content->'settings', 'null')::text AS settings
            FROM test_drafts WHERE author_id=@Author ORDER BY updated_at DESC,draft_id
            """, new { Author = author.Value }, cancellationToken: ct));
        return rows.Select(row => row.ToCard()).ToArray();
    }

    public async Task<DraftTestId> Create(UserId author, string name, CancellationToken ct) {
        var id = Guid.NewGuid();
        var now = time.GetUtcNow();
        var json = AppJson.Write(new TestContent(Name: name, Questions: [], Structure: [], Settings: new TestSettings(),
            Cover: new TestCover(Preset: "hills")));
        await using var db = await store.Open(ct);
        await db.ExecuteAsync(new CommandDefinition("""
            INSERT INTO test_drafts(draft_id,author_id,created_at,updated_at,revision,content)
            VALUES(@Id,@Author,@Now,@Now,1,CAST(@Json AS jsonb))
            """, new { Id = id, Author = author.Value, Now = now, Json = json }, cancellationToken: ct));
        return DraftTestId.Create(id);
    }

    public async Task<ErrOrNothing> Delete(DraftTestId draft, UserId author, CancellationToken ct) {
        await using var db = await store.Open(ct);
        await using var tx = await db.BeginTransactionAsync(ct);
        var exists = await db.ExecuteScalarAsync<bool>(new CommandDefinition("""
            SELECT EXISTS(SELECT 1 FROM test_drafts WHERE draft_id=@Id AND author_id=@Author FOR UPDATE)
            """, new { Id = draft.Value, Author = author.Value }, tx, cancellationToken: ct));
        if (!exists) return DraftErrors.NotFound;
        await db.ExecuteAsync(new CommandDefinition("""
            DELETE FROM publication_attachments WHERE publication_id IN
                (SELECT publication_id FROM draft_publications WHERE draft_id=@Id);
            DELETE FROM draft_publications WHERE draft_id=@Id;
            DELETE FROM test_drafts WHERE draft_id=@Id AND author_id=@Author;
            """, new { Id = draft.Value, Author = author.Value }, tx, cancellationToken: ct));
        await tx.CommitAsync(ct);
        return new Ok();
    }

    public async Task<ErrOr<DraftDetails>> Find(DraftTestId draft, UserId author, CancellationToken ct) {
        await using var db = await store.Open(ct);
        return await Read(db, null, draft, author, ct);
    }

    public async Task<ErrOr<DraftDetails>> Save(DraftTestId draft, UserId author, TestContent content, int revision, CancellationToken ct) {
        await using var db = await store.Open(ct);
        await using var tx = await db.BeginTransactionAsync(ct);
        return await Write(db, tx, draft, author, content, revision, ct);
    }

    public async Task<ErrOr<DraftDetails>> SaveMain(DraftTestId draft, UserId author, DraftMain main, CancellationToken ct) {
        await using var db = await store.Open(ct);
        await using var tx = await db.BeginTransactionAsync(ct);
        // Only this tab is last-write-wins. Merge into the locked revision, preserving the question bank and structure.
        var row = await Lock(db, tx, draft, author, ct);
        if (row is null) return DraftErrors.NotFound;
        var latest = PublicationRules.ReadStored(row.Content, false);
        var settings = main.Settings with { QuestionOrder = latest.Settings?.QuestionOrder ?? AnswerOrder.Preserve };
        var content = latest with { Name = main.Name?.Trim(), Cover = main.Cover, Settings = settings };
        return await Write(db, tx, draft, author, content, row.Revision, ct);
    }

    private async Task<ErrOr<DraftDetails>> Write(NpgsqlConnection db, NpgsqlTransaction tx, DraftTestId draft,
        UserId author, TestContent content, int revision, CancellationToken ct) {
        if (ContentRules.CheckDraft(content) is Err error) return error;
        var json = AppJson.Write(PublicationRules.Normalize(content));
        var current = await db.QuerySingleOrDefaultAsync<CurrentRevision>(new CommandDefinition("""
            SELECT revision, (CASE WHEN content#>>'{settings,navigation}'='SharedAndControlled'
                THEN jsonb_set(content,'{settings,attemptDurationSeconds}','null'::jsonb)
                ELSE content END) - 'color' - 'description' = CAST(@Json AS jsonb) AS unchanged
            FROM test_drafts WHERE draft_id=@Id AND author_id=@Author FOR UPDATE
            """, new { Id = draft.Value, Author = author.Value, Json = json }, tx, cancellationToken: ct));
        if (current is null) return DraftErrors.NotFound;
        if (!current.Unchanged && current.Revision != revision) return DraftErrors.RevisionChanged;

        if (await PostgresAttachments.Check(db, tx, author, content, ct) is Err denied) return denied;
        if (!current.Unchanged) {
            await db.ExecuteAsync(new CommandDefinition("""
                UPDATE test_drafts SET content=CAST(@Json AS jsonb), updated_at=@Now, revision=revision+1
                WHERE draft_id=@Id AND author_id=@Author
                """, new { Id = draft.Value, Author = author.Value, Json = json, Now = time.GetUtcNow() }, tx, cancellationToken: ct));
        }
        var result = await Read(db, tx, draft, author, ct);
        await tx.CommitAsync(ct);
        return result;
    }

    private static Task<DraftRow?> Lock(NpgsqlConnection db, NpgsqlTransaction tx, DraftTestId draft, UserId author, CancellationToken ct) =>
        db.QuerySingleOrDefaultAsync<DraftRow>(new CommandDefinition("""
            SELECT draft_id,revision,content::text,created_at FROM test_drafts WHERE draft_id=@Id AND author_id=@Author FOR UPDATE
            """, new { Id = draft.Value, Author = author.Value }, tx, cancellationToken: ct));

    public async Task<ErrOr<Guid>> Publish(DraftTestId draft, UserId author, int revision, CancellationToken ct) {
        await using var db = await store.Open(ct);
        await using var tx = await db.BeginTransactionAsync(ct);
        var row = await Lock(db, tx, draft, author, ct);
        if (row is null) return DraftErrors.NotFound;

        var previous = await db.QuerySingleOrDefaultAsync<Guid?>(new CommandDefinition("""
            SELECT publication_id FROM draft_publications WHERE draft_id=@DraftId AND draft_revision=@Revision
            """, new { row.DraftId, Revision = revision }, tx, cancellationToken: ct));
        if (previous is { } requested) return new Ok<Guid>(requested);
        if (revision != row.Revision) return DraftErrors.RevisionChanged;

        var content = PublicationRules.ReadStored(row.Content, false);
        if (PublicationRules.Check(content) is Err error) return error;

        var publicationId = Guid.NewGuid();
        await db.ExecuteAsync(new CommandDefinition("""
            INSERT INTO draft_publications(publication_id,draft_id,draft_revision,requested_at)
            VALUES(@PublicationId,@DraftId,@Revision,@Now)
            """, new { PublicationId = publicationId, row.DraftId, row.Revision, Now = time.GetUtcNow() }, tx, cancellationToken: ct));
        var keys = ContentRules.Attachments(content).Select(item => item.attachment.Data.File!.ObjectKey).Distinct().ToArray();
        if (keys.Length > 0) {
            if (await PostgresAttachments.Check(db, tx, author, content, ct) is Err denied) return denied;
            await db.ExecuteAsync(new CommandDefinition("""
                INSERT INTO publication_attachments(publication_id,object_key)
                SELECT @PublicationId,unnest(@Keys)
                """, new { PublicationId = publicationId, Keys = keys }, tx, cancellationToken: ct));
        }
        await Outbox.Add(db, tx, TopicNames.TestPublicationRequested, row.DraftId,
            new TestPublicationRequested(publicationId, draft, row.Revision, author.Value, content, row.CreatedAt), ct);
        await tx.CommitAsync(ct);
        return new Ok<Guid>(publicationId);
    }

    public Task Apply(NpgsqlConnection db, NpgsqlTransaction tx, TestCreated e, CancellationToken ct) =>
        db.ExecuteAsync(new CommandDefinition("""
            UPDATE draft_publications SET published_version=@TestVersionId
            WHERE draft_id=@DraftId AND publication_id=@PublicationId AND published_version IS NULL;
            UPDATE attachments a SET published=true FROM publication_attachments p
            JOIN draft_publications d USING(publication_id)
            WHERE p.object_key=a.object_key AND d.publication_id=@PublicationId
                AND d.draft_id=@DraftId AND d.published_version=@TestVersionId
            """, new { DraftId = e.DraftTestId.Value, TestVersionId = e.TestId.Value, e.PublicationId }, tx, cancellationToken: ct));

    private static async Task<ErrOr<DraftDetails>> Read(NpgsqlConnection db, NpgsqlTransaction? tx, DraftTestId draft,
        UserId author, CancellationToken ct) {
        using var rows = await db.QueryMultipleAsync(new CommandDefinition("""
            SELECT draft_id, revision, content::text, created_at
            FROM test_drafts WHERE draft_id=@Id AND author_id=@Author;
            SELECT p.publication_id,p.draft_revision,p.requested_at,p.published_version
            FROM draft_publications p JOIN test_drafts d USING(draft_id)
            WHERE p.draft_id=@Id AND d.author_id=@Author ORDER BY p.draft_revision DESC LIMIT 1
            """, new { Id = draft.Value, Author = author.Value }, tx, cancellationToken: ct));
        var row = await rows.ReadSingleOrDefaultAsync<DraftRow>();
        var publication = await rows.ReadSingleOrDefaultAsync<PublicationRow>();
        if (row is null) return DraftErrors.NotFound;
        return new Ok<DraftDetails>(new(draft, row.Revision, PublicationRules.ReadStored(row.Content, false),
            publication?.ToPublication()));
    }
}