using Dapper;
using Shared.Domain.Ids;
using TestTakingService.Core;

namespace TestTakingService.Database;

internal sealed partial class PostgresRuntime
{
    public async Task<IReadOnlyList<SubmissionMetric>> SubmissionMetrics(UserId teacher, CancellationToken ct) {
        await using var db = await store.Open(ct);
        // Both explicit and automatic submissions set finished_at in the same transaction
        // as the submission event. Outbox delivery (sent) is independent of acceptance.
        var rows = await db.QueryAsync<SubmissionMetric>(new CommandDefinition("""
            WITH closed AS (
                SELECT session_id,session_name,starts_at,pilot,
                       coalesce(submission_cutoff,least(ends_at,finished_at)) AS closed_at
                FROM session_runtime
                WHERE supervisor_id=@Teacher AND finished_at IS NOT NULL AND cancelled_at IS NULL
            ), all_attempts AS (
                SELECT session_id,student_id,started_at,finished_at,deadline FROM attempts
                UNION ALL
                SELECT session_id,student_id,started_at,finished_at,deadline FROM attempt_history
            ), pairs AS (
                SELECT a.session_id,a.student_id,
                       bool_or(a.finished_at BETWEEN a.started_at AND least(c.closed_at,a.deadline)) AS accepted
                FROM closed c JOIN all_attempts a USING(session_id)
                WHERE (c.starts_at IS NULL OR a.started_at>=c.starts_at) AND a.started_at<=c.closed_at
                GROUP BY a.session_id,a.student_id
            )
            SELECT c.session_id,c.session_name,c.closed_at,count(p.student_id)::int AS started,
                   count(*) FILTER (WHERE p.accepted)::int AS accepted,c.pilot
            FROM closed c LEFT JOIN pairs p USING(session_id)
            GROUP BY c.session_id,c.session_name,c.closed_at,c.pilot
            ORDER BY c.closed_at DESC,c.session_id
            """, new { Teacher = teacher.Value }, cancellationToken: ct));
        return rows.ToArray();
    }

    public async Task<bool> SetSubmissionPilot(UserId teacher, Guid sessionId, bool pilot, CancellationToken ct) {
        await using var db = await store.Open(ct);
        return await db.ExecuteAsync(new CommandDefinition("""
            UPDATE session_runtime SET pilot=@Pilot WHERE supervisor_id=@Teacher AND session_id=@SessionId
            AND finished_at IS NOT NULL AND cancelled_at IS NULL
            """, new { Teacher = teacher.Value, SessionId = sessionId, Pilot = pilot }, cancellationToken: ct)) == 1;
    }
}
