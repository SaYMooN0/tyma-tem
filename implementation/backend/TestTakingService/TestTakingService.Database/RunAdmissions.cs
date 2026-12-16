using System.Globalization;
using System.Security.Cryptography;
using Dapper;
using Npgsql;
using Shared.Domain.Errors;
using Shared.Domain.Ids;
using TestTakingService.Core;

namespace TestTakingService.Database;

internal sealed partial class PostgresRuntime
{
    private const int MaxWrongCodes = 5;

    public async Task<ErrOr<Guid>> Admit(UserId student, string? code, Guid? session, CancellationToken ct) {
        await using var db = await store.Open(ct);
        await using var tx = await db.BeginTransactionAsync(ct);
        var now = time.GetUtcNow();
        var rate = await db.QuerySingleAsync<int>(new CommandDefinition("""
            INSERT INTO admission_limits(student_id,failures,reset_at) VALUES(@Student,0,@Reset)
            ON CONFLICT(student_id) DO UPDATE SET
                failures=CASE WHEN admission_limits.reset_at<=@Now THEN 0 ELSE admission_limits.failures END,
                reset_at=CASE WHEN admission_limits.reset_at<=@Now THEN @Reset ELSE admission_limits.reset_at END
            RETURNING failures
            """, new { Student = student.Value, Now = now, Reset = now.AddMinutes(1) }, tx, cancellationToken: ct));
        if (rate >= MaxWrongCodes) return RuntimeErrors.TooManyCodes;

        if (code is { Length: 6 } && code.All(char.IsAsciiDigit)) {
            var activeSession = await db.QuerySingleOrDefaultAsync<Guid?>(new CommandDefinition("""
                SELECT session_id FROM runs WHERE join_code=@Code AND finished_at IS NULL
                    AND (CAST(@Session AS uuid) IS NULL OR session_id=@Session)
                """, new { Code = code, Session = session }, tx, cancellationToken: ct));
            if (activeSession is Guid selected) {
                var saved = await TryAdmitToRun(db, tx, selected, student.Value, code, ct);
                if (saved is Ok) {
                    await tx.CommitAsync(ct);
                    return new Ok<Guid>(selected);
                }
            }
        }

        await db.ExecuteAsync(new CommandDefinition("""
            UPDATE admission_limits SET failures=failures+1 WHERE student_id=@Student
            """, new { Student = student.Value }, tx, cancellationToken: ct));
        await tx.CommitAsync(ct);
        return RuntimeErrors.InvalidAdmission;
    }

    private async Task<ErrOrNothing> TryAdmitToRun(NpgsqlConnection db, NpgsqlTransaction tx, Guid session,
        Guid student, string code, CancellationToken ct) {
        var row = await ReadRuntime(db, tx, session, RuntimeLock.Shared, ct);
        if (row?.ReadRun() is not ControlledRun run ||
            row.Status(time.GetUtcNow(), row.ReadSettings(), run) is not (RuntimeStatus.Running or RuntimeStatus.Paused))
            return RuntimeErrors.InvalidAdmission;

        var matching = await db.ExecuteScalarAsync<bool>(new CommandDefinition("""
            SELECT EXISTS(SELECT 1 FROM runs r JOIN participants p USING(session_id)
              WHERE r.run_id=@RunId AND r.finished_at IS NULL AND r.join_code=@Code
                AND p.student_id=@Student AND p.eligible)
            """, new { run.RunId, Code = code, Student = student }, tx, cancellationToken: ct));
        if (!matching) return RuntimeErrors.InvalidAdmission;

        var inserted = await db.ExecuteAsync(new CommandDefinition("""
            INSERT INTO run_admissions(run_id,student_id) VALUES(@RunId,@Student) ON CONFLICT DO NOTHING
            """, new { run.RunId, Student = student }, tx, cancellationToken: ct));
        if (inserted > 0) await Notify(db, tx, session, false, ct);
        return new Ok();
    }

    private static Task<bool> IsAdmitted(NpgsqlConnection db, NpgsqlTransaction? tx, Guid session,
        Guid run, Guid student, CancellationToken ct) => db.ExecuteScalarAsync<bool>(new CommandDefinition("""
        SELECT EXISTS(SELECT 1 FROM run_admissions a JOIN participants p ON p.student_id=a.student_id
            WHERE a.run_id=@Run AND p.session_id=@Session AND a.student_id=@Student AND p.eligible)
        """, new { Session = session, Run = run, Student = student }, tx, cancellationToken: ct));

    private static Task<int> CountConnected(NpgsqlConnection db, NpgsqlTransaction? tx, Guid session,
        Guid run, DateTimeOffset now, CancellationToken ct) => db.ExecuteScalarAsync<int>(new CommandDefinition("""
        SELECT count(DISTINCT c.student_id)::int FROM presence_connections c
        JOIN run_admissions a ON a.student_id=c.student_id AND a.run_id=@Run
        JOIN participants p ON p.session_id=c.session_id AND p.student_id=c.student_id AND p.eligible
        WHERE c.session_id=@Session AND c.expires_at>@Now
        """, new { Session = session, Run = run, Now = now }, tx, cancellationToken: ct));

    private static async Task<ErrOrNothing> RegisterRun(NpgsqlConnection db, NpgsqlTransaction tx, Guid session,
        Guid run, DateTimeOffset now, CancellationToken ct) {
        for (var attempt = 0; attempt < 32; attempt++) {
            var code = RandomNumberGenerator.GetInt32(1_000_000).ToString("D6", CultureInfo.InvariantCulture);
            var inserted = await db.ExecuteAsync(new CommandDefinition("""
                INSERT INTO runs(run_id,session_id,started_at,join_code)
                SELECT @Run,@Session,@Now,@Code WHERE NOT EXISTS (
                    SELECT 1 FROM runs WHERE join_code=@Code AND (finished_at IS NULL OR finished_at>@ReuseBefore)
                ) ON CONFLICT DO NOTHING
                """, new { Run = run, Session = session, Now = now, Code = code, ReuseBefore = now.AddDays(-1) }, tx,
                cancellationToken: ct));
            if (inserted > 0) return new Ok();
        }
        return RuntimeErrors.CodeUnavailable;
    }
}