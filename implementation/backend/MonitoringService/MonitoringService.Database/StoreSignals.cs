using System.Text.Json;
using Dapper;
using MonitoringService.Core;
using Shared.Domain.Errors;
using Shared.Domain.Serialization;

namespace MonitoringService.Database;

internal sealed partial class PostgresMonitoringRepository
{
    private const string InsertAttempt = """
        INSERT INTO monitored_attempts(attempt_id,session_id,student_id,started_at)
        SELECT @AttemptId,@SessionId,@StudentId,@StartedAt
        WHERE NOT EXISTS (SELECT 1 FROM monitored_attempts WHERE attempt_id=@AttemptId AND started_at IS NOT NULL)
        ON CONFLICT(attempt_id) DO UPDATE SET started_at = EXCLUDED.started_at
        WHERE monitored_attempts.started_at IS NULL
          AND monitored_attempts.session_id = EXCLUDED.session_id
          AND monitored_attempts.student_id = EXCLUDED.student_id;
        """;

    public async Task<ErrOr<IReadOnlyList<Guid>>> Append(
        AttemptScope attempt, IReadOnlyList<BrowserEvent> events, DateTimeOffset startedAt, DateTimeOffset now, CancellationToken ct) {
        const string lockAttempt = """
            SELECT attempt_id AS "AttemptId", session_id AS "SessionId", student_id AS "StudentId",
                   finished_at AS "FinishedAt", gather_after AS "GatherAfter", gathered_at AS "GatheredAt",
                   log_status AS "LogStatus", event_count AS "EventCount", started_at AS "StartedAt"
            FROM monitored_attempts WHERE attempt_id = @AttemptId FOR UPDATE
            """;

        await using var connection = await database.Open(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        var attemptId = attempt.AttemptId.Value;

        await connection.ExecuteAsync(new CommandDefinition(InsertAttempt, new {
            AttemptId = attemptId,
            SessionId = attempt.SessionId.Value,
            StartedAt = startedAt,
            StudentId = attempt.StudentId.Value
        }, transaction, cancellationToken: ct));

        var log = await connection.QuerySingleAsync<AttemptRow>(
            new CommandDefinition(lockAttempt, new { AttemptId = attemptId }, transaction, cancellationToken: ct));
        if (log.SessionId != attempt.SessionId.Value || log.StudentId != attempt.StudentId.Value)
            return MonitoringErrors.InvalidScope;

        if (events.Any(e => e.OccurredAt < startedAt || e.OccurredAt > now || e.OccurredAt > log.FinishedAt))
            return MonitoringErrors.OutsideAttempt;
        var unique = events.Distinct().OrderBy(e => e.EventId).ToArray();
        if (unique.DistinctBy(e => e.EventId).Count() != unique.Length ||
            unique.DistinctBy(e => (e.PageInstanceId, e.Sequence)).Count() != unique.Length)
            return MonitoringErrors.Conflict;
        var batch = JsonSerializer.Serialize(unique.Select(signal => new {
            event_id = signal.EventId,
            page_instance_id = signal.PageInstanceId,
            sequence = signal.Sequence,
            occurred_at = signal.OccurredAt,
            question_id = signal.QuestionId,
            signal = signal.Signal
        }), AppJson.Options);
        // The attempt lock serializes pages, including legacy rows without a unique page/sequence constraint.
        var conflict = await connection.ExecuteScalarAsync<bool>(new CommandDefinition("""
            SELECT EXISTS (
                SELECT 1 FROM monitoring_events e JOIN jsonb_to_recordset(CAST(@Batch AS jsonb)) AS b(
                    event_id uuid, page_instance_id uuid, sequence bigint
                ) USING(page_instance_id,sequence)
                WHERE e.attempt_id=@AttemptId AND e.event_id<>b.event_id
            )
            """, new { Batch = batch, AttemptId = attemptId }, transaction, cancellationToken: ct));
        if (conflict) return MonitoringErrors.Conflict;
        if (log.GatheredAt is null && (log.GatherAfter is null || now < log.GatherAfter)) {
            const string insertEvents = """
                INSERT INTO monitoring_events
                    (event_id, attempt_id, page_instance_id, sequence, occurred_at, received_at, question_id, signal)
                SELECT event_id, @AttemptId, page_instance_id, sequence, occurred_at, @Now, question_id, signal
                FROM jsonb_to_recordset(CAST(@Batch AS jsonb)) AS events(
                    event_id uuid, page_instance_id uuid, sequence bigint, occurred_at timestamptz,
                    question_id uuid, signal jsonb
                )
                WHERE CAST(@FinishedAt AS timestamptz) IS NULL OR occurred_at <= @FinishedAt
                ORDER BY event_id
                ON CONFLICT (event_id) DO NOTHING
                """;

            await connection.ExecuteAsync(new CommandDefinition(insertEvents, new {
                AttemptId = attemptId,
                Now = now,
                log.FinishedAt,
                Batch = batch
            }, transaction, cancellationToken: ct));
        }

        const string findSaved = """
            SELECT e.event_id FROM monitoring_events e JOIN jsonb_to_recordset(CAST(@Batch AS jsonb)) AS b(
                event_id uuid, page_instance_id uuid, sequence bigint, occurred_at timestamptz, question_id uuid, signal jsonb
            ) USING(event_id,page_instance_id,sequence,occurred_at,question_id,signal)
            WHERE e.attempt_id=@AttemptId ORDER BY e.event_id
            """;
        var acknowledged = (await connection.QueryAsync<Guid>(new CommandDefinition(findSaved, new {
            AttemptId = attemptId,
            Batch = batch
        }, transaction, cancellationToken: ct))).ToArray();
        if (acknowledged.Length != unique.Length)
            return log.GatheredAt.HasValue || now >= log.GatherAfter ? MonitoringErrors.OutsideAttempt : MonitoringErrors.Conflict;
        await transaction.CommitAsync(ct);
        return new Ok<IReadOnlyList<Guid>>(acknowledged);
    }

    public async Task<ErrOr<DateTimeOffset>> Sample(
        AttemptScope attempt, PresenceSample sample, DateTimeOffset startedAt, DateTimeOffset now, CancellationToken ct) {
        await using var db = await database.Open(ct);
        await using var tx = await db.BeginTransactionAsync(ct);
        var args = new {
            AttemptId = attempt.AttemptId.Value,
            SessionId = attempt.SessionId.Value,
            StudentId = attempt.StudentId.Value,
            StartedAt = startedAt,
            Now = now,
            sample.PageInstanceId,
            sample.Sequence,
            sample.Visible,
            sample.Focused
        };
        var allowed = await db.ExecuteScalarAsync<bool>(new CommandDefinition(InsertAttempt + """
            SELECT finished_at IS NULL FROM monitored_attempts
            WHERE attempt_id=@AttemptId AND session_id=@SessionId AND student_id=@StudentId FOR UPDATE
            """, args, tx, cancellationToken: ct));
        if (!allowed || now < startedAt) return MonitoringErrors.OutsideAttempt;
        var received = await db.QuerySingleOrDefaultAsync<DateTimeOffset?>(new CommandDefinition("""
            INSERT INTO presence_points(attempt_id,page_instance_id,sequence,visible,focused,received_at)
            SELECT @AttemptId,@PageInstanceId,@Sequence,@Visible,@Focused,@Now
            WHERE NOT EXISTS (SELECT 1 FROM presence_points WHERE attempt_id=@AttemptId
                AND page_instance_id=@PageInstanceId AND sequence>@Sequence)
            ON CONFLICT DO NOTHING;
            SELECT received_at FROM presence_points WHERE attempt_id=@AttemptId AND page_instance_id=@PageInstanceId
                AND sequence=@Sequence AND visible=@Visible AND focused=@Focused
            """, args, tx, cancellationToken: ct));
        if (received is null) return MonitoringErrors.Conflict;
        await tx.CommitAsync(ct);
        return new Ok<DateTimeOffset>(received.Value);
    }
}