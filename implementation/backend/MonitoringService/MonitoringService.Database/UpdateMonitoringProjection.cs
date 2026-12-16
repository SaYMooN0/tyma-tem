using System.Data.Common;
using Dapper;
using MonitoringService.Core;
using Shared.Domain.Errors;
using Shared.Domain.Ids;
using Shared.Domain.Tests;
using Shared.Infrastructure.Postgres;
using Shared.IntegrationEvents;

namespace MonitoringService.Database;

internal sealed partial class PostgresMonitoringRepository
{
    public Task UpdateSessionAccess(
        SessionId session, UserId supervisor, long revision, DbTransaction transaction, CancellationToken ct) {
        const string sql = """
            INSERT INTO monitored_sessions (session_id, supervisor_id, participants_revision)
            VALUES (@SessionId, @SupervisorId, @Revision)
            ON CONFLICT (session_id) DO UPDATE
            SET supervisor_id = EXCLUDED.supervisor_id, participants_revision = EXCLUDED.participants_revision
            WHERE monitored_sessions.participants_revision < EXCLUDED.participants_revision
            """;

        return ConnectionOf(transaction).ExecuteAsync(new CommandDefinition(sql, new {
            SessionId = session.Value,
            SupervisorId = supervisor.Value,
            Revision = revision
        }, transaction, cancellationToken: ct));
    }

    public async Task<ErrOrNothing> SetAttemptFinished(
        AttemptScope attempt, DateTimeOffset startedAt, DateTimeOffset finishedAt, DateTimeOffset gatherAfter,
        DbTransaction transaction, CancellationToken ct) {
        const string sql = """
            INSERT INTO monitored_attempts (attempt_id, session_id, student_id, started_at, finished_at, gather_after)
            VALUES (@AttemptId, @SessionId, @StudentId, @StartedAt, @FinishedAt, @GatherAfter)
            ON CONFLICT (attempt_id) DO UPDATE
            SET started_at = EXCLUDED.started_at,
                finished_at = COALESCE(monitored_attempts.finished_at, EXCLUDED.finished_at),
                gather_after = COALESCE(monitored_attempts.gather_after, EXCLUDED.gather_after)
            WHERE monitored_attempts.session_id = EXCLUDED.session_id
              AND monitored_attempts.student_id = EXCLUDED.student_id
            """;

        var updated = await ConnectionOf(transaction).ExecuteAsync(new CommandDefinition(sql, new {
            AttemptId = attempt.AttemptId.Value,
            SessionId = attempt.SessionId.Value,
            StudentId = attempt.StudentId.Value,
            StartedAt = startedAt,
            FinishedAt = finishedAt,
            GatherAfter = gatherAfter
        }, transaction, cancellationToken: ct));

        return updated == 1
            ? new Ok()
            : new Err(ErrKind.Conflict, "monitoring_scope_conflict", "Attempt completion conflicts with the stored monitoring scope.");
    }

    public async Task GatherDue(DateTimeOffset now, CancellationToken ct) {
        const string findDue = """
            SELECT attempt_id AS "AttemptId", session_id AS "SessionId", student_id AS "StudentId", finished_at AS "FinishedAt"
            FROM monitored_attempts
            WHERE gathered_at IS NULL AND gather_after <= @Now
            ORDER BY gather_after, attempt_id
            LIMIT 50 FOR UPDATE SKIP LOCKED
            """;

        const string summarize = """
            WITH pages AS (
                SELECT count(*) AS event_count, count(DISTINCT sequence) AS observed_sequences, max(sequence) AS last_sequence
                FROM monitoring_events
                WHERE attempt_id = @AttemptId AND occurred_at <= @FinishedAt
                GROUP BY page_instance_id
            )
            SELECT COALESCE(sum(event_count), 0)::int AS "EventCount",
                   COALESCE(bool_or(observed_sequences <> last_sequence), false) AS "HasGap"
            FROM pages
            """;

        const string gather = """
            UPDATE monitored_attempts
            SET gathered_at = @Now, log_status = @Status, event_count = @EventCount WHERE attempt_id = @AttemptId
            """;

        await using var connection = await database.Open(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var due = await connection.QueryAsync<AttemptKeyRow>(new CommandDefinition(
            findDue, new { Now = now }, transaction, cancellationToken: ct));

        foreach (var row in due) {
            var count = await connection.QuerySingleAsync<SignalCount>(new CommandDefinition(
                summarize, new { row.AttemptId, row.FinishedAt }, transaction, cancellationToken: ct));
            var status = count.HasGap ? MonitoringLogStatus.Incomplete : MonitoringLogStatus.Ready;
            await connection.ExecuteAsync(new CommandDefinition(gather, new {
                row.AttemptId,
                Now = now,
                Status = status.ToString(),
                count.EventCount
            }, transaction, cancellationToken: ct));

            var message = new MonitoringLogsGathered(
                row.AttemptId, row.SessionId, row.StudentId, row.AttemptId, status, count.EventCount, now);
            await Outbox.Add(connection, transaction, TopicNames.MonitoringLogsGathered,
                row.AttemptId.ToString(), message, ct);
        }

        await transaction.CommitAsync(ct);
    }
}