using Dapper;
using GradingService.Core;
using Npgsql;
using Shared.Domain.Errors;
using Shared.Domain.Ids;
using Shared.Domain.Serialization;
using Shared.Infrastructure.Postgres;
using Shared.IntegrationEvents;

namespace GradingService.Database;

internal sealed class GradingRepository(PlatformDatabase database, TimeProvider time) : IGradingRepository, IGradingProjection
{
    private const string ReadCardSql = """
        SELECT work::text AS "Work", monitoring::text AS "Monitoring"
        FROM attempt_grading
        WHERE attempt_id = @AttemptId AND supervisor_id = @SupervisorId
        """;

    public async Task<ErrOr<GradingCard>> Find(AttemptId attemptId, UserId supervisorId, CancellationToken ct) {
        await using var db = await database.Open(ct);
        var row = await db.QuerySingleOrDefaultAsync<CardRow>(new CommandDefinition(ReadCardSql,
            new { AttemptId = attemptId.Value, SupervisorId = supervisorId.Value }, cancellationToken: ct));
        return row is null ? GradingErrors.NotFound : new Ok<GradingCard>(row.ToCard());
    }

    public async Task<ErrOr<GradingCard>> Save(AttemptId attemptId, UserId supervisorId,
        IReadOnlyCollection<ManualGrade> grades, int revision, CancellationToken ct) {
        await using var db = await database.Open(ct);
        await using var tx = await db.BeginTransactionAsync(ct);
        var row = await db.QuerySingleOrDefaultAsync<CardRow>(new CommandDefinition(ReadCardSql + " FOR UPDATE",
            new { AttemptId = attemptId.Value, SupervisorId = supervisorId.Value }, tx, cancellationToken: ct));
        if (row is null)
            return GradingErrors.NotFound;

        var card = row.ToCard();
        return card.Work.Apply(grades, revision, time.GetUtcNow()) switch {
            Err error => error,
            Ok<GradingWork> reviewed => await SaveReviewedWork(db, tx, card, reviewed.Value, ct)
        };
    }

    private static async Task<Ok<GradingCard>> SaveReviewedWork(
        NpgsqlConnection db, NpgsqlTransaction tx, GradingCard card, GradingWork updated, CancellationToken ct) {
        if (!ReferenceEquals(updated, card.Work)) {
            await db.ExecuteAsync(new CommandDefinition("""
                UPDATE attempt_grading SET work = CAST(@Work AS jsonb) WHERE attempt_id = @AttemptId
                """, new { updated.Submission.AttemptId, Work = AppJson.Write(updated) }, tx, cancellationToken: ct));
            await EnqueueGrade(db, tx, updated, ct);
        }

        await tx.CommitAsync(ct);
        return new Ok<GradingCard>(card with { Work = updated });
    }

    public Task<ErrOrNothing> Apply(
        IntegrationEvent evt, NpgsqlConnection db, NpgsqlTransaction tx, CancellationToken ct) =>
        evt switch {
            AttemptFinished submission => ApplySubmission(db, tx, submission, ct),
            MonitoringLogsGathered monitoring => AttachMonitoring(db, tx, monitoring, ct),
            _ => Task.FromResult<ErrOrNothing>(new Ok())
        };

    private async Task<ErrOrNothing> ApplySubmission(
        NpgsqlConnection db, NpgsqlTransaction tx, AttemptFinished submission, CancellationToken ct) {
        if (submission.AttemptId == Guid.Empty || submission.SessionId == Guid.Empty || submission.StudentId == Guid.Empty ||
            submission.SupervisorId == Guid.Empty || submission.AttemptNumber < 1 ||
            submission.Questions.Any(question => question.QuestionId == Guid.Empty || question.MaxScore <= 0m) ||
            submission.Questions.DistinctBy(question => question.QuestionId).Count() != submission.Questions.Length)
            return new Err(ErrKind.Validation, "invalid_grading_snapshot", "Invalid attempt grading snapshot.");

        var work = GradingWork.Create(GradingSubmission.FromEvent(submission), time.GetUtcNow());
        var applied = await db.ExecuteAsync(new CommandDefinition("""
            INSERT INTO attempt_grading (attempt_id, session_id, student_id, supervisor_id, work)
            VALUES (@AttemptId, @SessionId, @StudentId, @SupervisorId, CAST(@Work AS jsonb))
            ON CONFLICT (attempt_id) DO UPDATE SET supervisor_id = excluded.supervisor_id, work = excluded.work
            WHERE attempt_grading.work IS NULL
              AND attempt_grading.session_id = excluded.session_id
              AND attempt_grading.student_id = excluded.student_id
            """, new {
            submission.AttemptId,
            submission.SessionId,
            submission.StudentId,
            submission.SupervisorId,
            Work = AppJson.Write(work)
        }, tx, cancellationToken: ct));

        if (applied > 0)
            await EnqueueGrade(db, tx, work, ct);
        return new Ok();
    }

    private static async Task<ErrOrNothing> AttachMonitoring(
        NpgsqlConnection db, NpgsqlTransaction tx, MonitoringLogsGathered monitoring, CancellationToken ct) {
        if (monitoring.AttemptId == Guid.Empty || monitoring.SessionId == Guid.Empty ||
            monitoring.StudentId == Guid.Empty || monitoring.LogId == Guid.Empty || monitoring.EventCount < 0 ||
            !Enum.IsDefined(monitoring.Status))
            return new Err(ErrKind.Validation, "invalid_monitoring_summary", "Invalid attempt monitoring summary.");

        var summary = new MonitoringSummary(monitoring.LogId, monitoring.Status,
            monitoring.EventCount, monitoring.GatheredAt);
        await db.ExecuteAsync(new CommandDefinition("""
            INSERT INTO attempt_grading (attempt_id, session_id, student_id, monitoring, monitoring_gathered_at)
            VALUES (@AttemptId, @SessionId, @StudentId, CAST(@Summary AS jsonb), @GatheredAt)
            ON CONFLICT (attempt_id) DO UPDATE SET monitoring = excluded.monitoring,
                monitoring_gathered_at = excluded.monitoring_gathered_at
            WHERE (attempt_grading.monitoring_gathered_at IS NULL
                    OR attempt_grading.monitoring_gathered_at < excluded.monitoring_gathered_at)
              AND attempt_grading.session_id = excluded.session_id
              AND attempt_grading.student_id = excluded.student_id
            """, new {
            monitoring.AttemptId,
            monitoring.SessionId,
            monitoring.StudentId,
            Summary = AppJson.Write(summary),
            GatheredAt = monitoring.GatheredAt.UtcDateTime
        }, tx, cancellationToken: ct));
        return new Ok();
    }

    private static async Task EnqueueGrade(
        NpgsqlConnection db, NpgsqlTransaction tx, GradingWork work, CancellationToken ct) {
        if (work.Grade is not { } grade)
            return;

        var submission = work.Submission;
        var body = new AttemptGraded(submission.AttemptId, submission.SessionId, submission.StudentId,
            grade.Version, grade.Score, grade.MaxScore, grade.GradedAt,
            submission.Questions.Zip(work.Points).ToDictionary(pair => pair.First.QuestionId, pair => pair.Second!.Value));
        await Outbox.Add(db, tx, TopicNames.AttemptGraded, submission.AttemptId, body, ct);
    }
}