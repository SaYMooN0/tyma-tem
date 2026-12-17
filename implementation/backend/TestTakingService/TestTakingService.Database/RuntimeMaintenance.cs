using Dapper;
using Npgsql;

namespace TestTakingService.Database;

internal sealed partial class PostgresRuntime
{
    private sealed record Opening(Guid SessionId, long StateVersion);

    public async Task ProcessRuntimeClock(CancellationToken ct) {
        await using var db = await store.Open(ct);
        var now = time.GetUtcNow();
        await using (var tx = await db.BeginTransactionAsync(ct)) {
            var opened = await db.QueryAsync<Opening>(new CommandDefinition("""
                WITH ready AS (
                    SELECT session_id FROM session_runtime WHERE prepared_revision>0 AND prepared_revision>=details_revision
                      AND NOT opened_announced AND finished_at IS NULL AND cancelled_at IS NULL
                      AND (starts_at IS NULL OR starts_at<=@Now) AND (ends_at IS NULL OR ends_at>@Now)
                    ORDER BY starts_at,session_id LIMIT 100 FOR UPDATE SKIP LOCKED
                )
                UPDATE session_runtime r SET opened_announced=true,state_version=state_version+1
                FROM ready WHERE r.session_id=ready.session_id RETURNING r.session_id,r.state_version
                """, new { Now = now }, tx, cancellationToken: ct));
            foreach (var session in opened)
                await Notify(db, tx, session.SessionId, false, ct, session.StateVersion);
            await tx.CommitAsync(ct);
        }

        var sessions = await db.QueryAsync<Guid>(new CommandDefinition("""
            SELECT DISTINCT a.session_id FROM attempts a JOIN session_runtime r USING(session_id)
            WHERE a.finished_at IS NULL AND (r.ends_at<=@Now OR
                (a.run_id IS NULL AND a.deadline<=@Now))
            ORDER BY a.session_id LIMIT 30
            """, new { Now = now }, cancellationToken: ct));
        foreach (var session in sessions) {
            await using var tx = await db.BeginTransactionAsync(ct);
            var row = await ReadRuntime(db, tx, session, RuntimeLock.Exclusive, ct);
            if (row is null)
                continue;
            var expired = await db.QueryAsync<AttemptRow>(new CommandDefinition($"""
                SELECT {AttemptColumns} FROM attempts WHERE session_id=@Session AND finished_at IS NULL
                    AND (CAST(@End AS timestamptz)<=@Now OR (run_id IS NULL AND deadline<=@Now))
                ORDER BY deadline,student_id LIMIT 250 FOR UPDATE
                """, new { Session = session, End = row.EndsAt, Now = now },
                tx, cancellationToken: ct));
            foreach (var attempt in expired)
                await FinishIfElapsed(db, tx, row, attempt, now, ct);
            await tx.CommitAsync(ct);
        }

        await CloseExpiredQuestions(db, now, ct);
    }

    private static async Task CloseExpiredQuestions(NpgsqlConnection db, DateTimeOffset now, CancellationToken ct) {
        await using var tx = await db.BeginTransactionAsync(ct);
        var expired = await db.QueryAsync<RuntimeRow>(new CommandDefinition($"""
            SELECT {RuntimeColumns} FROM session_runtime r LEFT JOIN runtime_tests t USING(test_version_id)
            WHERE r.active_run IS NOT NULL AND r.active_run->>'pausedAt' IS NULL AND r.active_run->>'accepting'='true'
                AND (r.active_run->>'questionDeadline')::timestamptz<=@Now
            ORDER BY r.session_id LIMIT 100 FOR UPDATE OF r SKIP LOCKED
            """, new { Now = now }, tx, cancellationToken: ct));
        foreach (var row in expired) {
            var run = row.ReadRun();
            if (run is null) continue;
            row.ActiveRun = Shared.Domain.Serialization.AppJson.Write(run with { Accepting = false });
            await WriteRuntime(db, tx, row, ct);
        }
        await tx.CommitAsync(ct);
    }

    public async Task PruneSentAttempts(CancellationToken ct) {
        await using var db = await store.Open(ct);
        await db.ExecuteAsync(new CommandDefinition("""
            WITH archived AS (
                DELETE FROM attempts WHERE attempt_id IN (
                    SELECT attempt_id FROM attempts WHERE sent AND finished_at<@Cutoff
                    ORDER BY finished_at LIMIT 1000 FOR UPDATE SKIP LOCKED
                ) RETURNING attempt_id,session_id,student_id,run_id,attempt_number,started_at,deadline,finished_at,
                            position,variant,answers
            )
            INSERT INTO attempt_history(attempt_id,session_id,student_id,run_id,attempt_number,started_at,deadline,
                                        finished_at,position,variant,answers)
            SELECT attempt_id,session_id,student_id,run_id,attempt_number,started_at,deadline,finished_at,position,
                   variant,answers FROM archived
            """, new { Cutoff = time.GetUtcNow() - TimeSpan.FromDays(1) }, cancellationToken: ct));
    }

    public async Task TouchPresence(Guid connection, Guid session, Guid student, CancellationToken ct) {
        await using var db = await store.Open(ct);
        var expires = time.GetUtcNow() + TimeSpan.FromSeconds(45);
        var inserted = await db.ExecuteScalarAsync<bool>(new CommandDefinition("""
            INSERT INTO presence_connections(connection_id,session_id,student_id,expires_at)
            VALUES(@Connection,@Session,@Student,@Expires)
            ON CONFLICT(connection_id) DO UPDATE SET expires_at=excluded.expires_at
            RETURNING (xmax=0)
            """, new { Connection = connection, Session = session, Student = student, Expires = expires }, cancellationToken: ct));
        if (inserted) await Notify(db, null, session, false, ct);
    }

    public async Task Disconnect(Guid connection, CancellationToken ct) {
        await using var db = await store.Open(ct);
        var session = await db.QuerySingleOrDefaultAsync<Guid?>(new CommandDefinition("""
            DELETE FROM presence_connections WHERE connection_id=@Connection RETURNING session_id
            """, new { Connection = connection }, cancellationToken: ct));
        if (session.HasValue) await Notify(db, null, session.Value, false, ct);
    }

    public async Task ExpirePresence(CancellationToken ct) {
        await using var db = await store.Open(ct);
        var expired = await db.QueryAsync<Guid>(new CommandDefinition("""
            WITH expired AS (DELETE FROM presence_connections WHERE expires_at<=@Now RETURNING session_id)
            SELECT DISTINCT session_id FROM expired
            """, new { Now = time.GetUtcNow() }, cancellationToken: ct));
        foreach (var session in expired) await Notify(db, null, session, false, ct);
        await db.ExecuteAsync(new CommandDefinition("DELETE FROM admission_limits WHERE reset_at<=@Now",
            new { Now = time.GetUtcNow() }, cancellationToken: ct));
    }
}