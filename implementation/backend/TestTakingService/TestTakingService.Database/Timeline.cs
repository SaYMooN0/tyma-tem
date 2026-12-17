using Dapper;
using Npgsql;
using Shared.Domain.Errors;
using Shared.Domain.Ids;
using TestTakingService.Core;

namespace TestTakingService.Database;

internal sealed partial class PostgresRuntime
{
    private static Task RecordAction(NpgsqlConnection db, NpgsqlTransaction tx, Guid attemptId,
        DateTimeOffset now, int position, Guid? questionId, string kind, CancellationToken ct) =>
        db.ExecuteAsync(new CommandDefinition("""
            INSERT INTO attempt_actions(attempt_id, occurred_at, position, question_id, kind)
            VALUES(@AttemptId,@Now,@Position,@QuestionId,@Kind)
            """, new { AttemptId = attemptId, Now = now, Position = position, QuestionId = questionId, Kind = kind },
            tx, cancellationToken: ct));

    public async Task<ErrOr<IReadOnlyList<TimelineEntry>>> Timeline(
        Guid session, UserId teacher, Guid? attemptId, CancellationToken ct, DateTimeOffset? after = null, int? known = null) {
        await using var db = await store.Open(ct);
        var args = new { Session = session, Teacher = teacher.Value, Attempt = attemptId, After = after?.ToUniversalTime(), Known = known };
        const string sql = """
            SELECT EXISTS(SELECT 1 FROM session_runtime WHERE session_id=@Session AND supervisor_id=@Teacher);
            WITH work AS (
                SELECT attempt_id, student_id, run_id, attempt_number, started_at, finished_at
                FROM attempts WHERE session_id=@Session AND (@Attempt::uuid IS NULL OR attempt_id=@Attempt)
                UNION ALL
                SELECT attempt_id, student_id, run_id, attempt_number, started_at, finished_at
                FROM attempt_history WHERE session_id=@Session AND (@Attempt::uuid IS NULL OR attempt_id=@Attempt)
            ), entries AS (
            SELECT w.student_id, w.attempt_id, w.attempt_number, e.occurred_at, e.position, e.question_id, e.kind,
                   count(*) FILTER (WHERE e.occurred_at<=@After) OVER () AS prefix_count
            FROM work w JOIN session_runtime s ON s.session_id=@Session AND s.supervisor_id=@Teacher
            CROSS JOIN LATERAL (
                SELECT w.started_at AS occurred_at, NULL::int AS position, NULL::uuid AS question_id, 'Started' AS kind
                UNION ALL SELECT w.finished_at, NULL, NULL, 'Submitted' WHERE w.finished_at IS NOT NULL
                UNION ALL SELECT occurred_at, position, question_id, kind FROM attempt_actions WHERE attempt_id=w.attempt_id
                UNION ALL SELECT occurred_at, position, question_id, 'Navigated' FROM run_transitions
                    WHERE run_id=w.run_id AND occurred_at>=w.started_at AND (w.finished_at IS NULL OR occurred_at<=w.finished_at)
            ) e
            )
            -- A transaction may commit after the previous poll with an earlier timestamp.
            -- If the prefix changed, send a complete snapshot instead of skipping that action.
            SELECT student_id, attempt_id, attempt_number, occurred_at AS "At", position, question_id, kind
            FROM entries WHERE @After::timestamptz IS NULL OR occurred_at>@After OR prefix_count IS DISTINCT FROM @Known
            ORDER BY occurred_at, attempt_id, CASE kind WHEN 'Started' THEN 0 WHEN 'Submitted' THEN 2 ELSE 1 END
            """;
        using var rows = await db.QueryMultipleAsync(new CommandDefinition(sql, args, cancellationToken: ct));
        if (!await rows.ReadSingleAsync<bool>()) return RuntimeErrors.NotFound;
        return new Ok<IReadOnlyList<TimelineEntry>>((await rows.ReadAsync<TimelineEntry>()).AsList());
    }
}
