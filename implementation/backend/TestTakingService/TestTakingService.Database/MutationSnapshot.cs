using Dapper;
using Microsoft.Extensions.Caching.Memory;
using Npgsql;
using Shared.Domain.Tests.Rules;

namespace TestTakingService.Database;

internal sealed partial class PostgresRuntime
{
    private sealed record CachedRun(long Version, ControlledRun Run);

    private void CacheRun(RuntimeRow row, ControlledRun run) {
        foreach (var question in run.Variant.Questions) ContentRules.RequireValid(question.ContentItems, true);
        cache.Set(row.SessionId, new CachedRun(row.StateVersion, run), new MemoryCacheEntryOptions()
            .SetSize(1024 + 6L * row.ActiveRun!.Length).SetSlidingExpiration(TimeSpan.FromMinutes(5)));
    }

    private async Task<(RuntimeRow?, AttemptRow?, ControlledRun?)> LockMutation(NpgsqlConnection db,
        NpgsqlTransaction tx, Guid session, Guid student, Guid attemptId, CancellationToken ct) {
        var cached = cache.Get<CachedRun>(session);
        // Keep the lock order shared by Start, submission and session commands. The database
        // checks the version under the runtime lock. A run's variant is immutable across versions.
        const string sql = """
            SELECT r.session_id, r.supervisor_id, r.starts_at, r.ends_at, r.monitoring_enabled, r.obfuscation_enabled,
                   r.details_revision, r.prepared_revision, r.finished_at, r.cancelled_at, r.state_version, t.settings::text,
                   CASE WHEN r.state_version<>@Version THEN r.active_run::text END AS active_run
            FROM session_runtime r LEFT JOIN runtime_tests t USING(test_version_id)
            WHERE r.session_id=@Session FOR SHARE OF r;

            SELECT eligible FROM participants WHERE session_id=@Session AND student_id=@Student FOR UPDATE;

            SELECT attempt_id,session_id,student_id,run_id,attempt_number,started_at,deadline,finished_at,position,
                   CASE WHEN run_id IS NULL OR run_id IS DISTINCT FROM @Run THEN variant::text END AS variant,
                   answers::text,question_deadlines::text,preload_secret,
                   EXISTS(SELECT 1 FROM run_admissions ad WHERE ad.run_id=a.run_id AND ad.student_id=@Student) AS admitted
            FROM attempts a WHERE session_id=@Session AND attempt_id=@Attempt AND student_id=@Student FOR UPDATE
            """;
        using var rows = await db.QueryMultipleAsync(new CommandDefinition(sql, new {
            Session = session, Student = student, Attempt = attemptId, Version = cached?.Version ?? -1, Run = cached?.Run.RunId
        }, tx, cancellationToken: ct));
        var row = await rows.ReadSingleOrDefaultAsync<RuntimeRow>();
        var eligible = await rows.ReadSingleOrDefaultAsync<bool>();
        var attempt = await rows.ReadSingleOrDefaultAsync<AttemptRow>();
        if (row is null || attempt is null) return (row, attempt, null);
        attempt.Admitted &= eligible;
        var run = cached?.Version == row.StateVersion ? cached.Run : row.ReadRun();
        if (run is not null && cached?.Version != row.StateVersion) CacheRun(row, run);
        if (cached is not null && attempt.RunId == cached.Run.RunId) attempt.Snapshot = cached.Run.Variant;
        else if (run is not null && attempt.RunId == run.RunId) attempt.Snapshot = run.Variant;
        return (row, attempt, run);
    }
}
