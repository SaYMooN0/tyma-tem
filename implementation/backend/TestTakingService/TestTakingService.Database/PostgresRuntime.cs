using System.Text.Json;
using Dapper;
using Npgsql;
using Shared.Auth;
using Shared.Domain.Errors;
using Shared.Domain.Ids;
using Shared.Domain.Serialization;
using Shared.Domain.Tests.Rules;
using Shared.Domain.Tests;
using Shared.Domain.Users;
using Shared.Infrastructure.Kafka;
using Shared.Infrastructure.Postgres;
using Shared.IntegrationEvents;
using Shared.WebApplication.Results;
using Shared.WebApplication.TestStorage;
using Shared.WebApplication;
using TestTakingService.Core;

namespace TestTakingService.Database;

internal sealed partial class PostgresRuntime(PlatformDatabase store, TestStorageClient storage, TimeProvider time)
    : IRuntimeQueries, IRuntimeCommands, IAttempts, IRuntimePresence, IRuntimeProjection
{
    private sealed class RuntimeRow
    {
        public Guid SessionId { get; set; }
        public Guid? TestVersionId { get; set; }
        public Guid? SupervisorId { get; set; }
        public string? SessionName { get; set; }
        public string[] GroupIds { get; set; } = [];
        public Guid[] StudentIds { get; set; } = [];
        public DateTimeOffset? StartsAt { get; set; }
        public DateTimeOffset? EndsAt { get; set; }
        public int? MaxAttempts { get; set; }
        public bool MonitoringEnabled { get; set; }
        public bool ObfuscationEnabled { get; set; }
        public bool BlockSuspiciousActions { get; set; }
        public int ScheduleRevision { get; set; }
        public int DetailsRevision { get; set; }
        public int PreparedRevision { get; set; }
        public int RosterRevision { get; set; }
        public bool OpenedAnnounced { get; set; }
        public long StateVersion { get; set; }
        public DateTimeOffset? FinishedAt { get; set; }
        public DateTimeOffset? CancelledAt { get; set; }
        public int Attempts { get; set; }
        public int RunNumber { get; set; }
        public string? ActiveRun { get; set; }
        public string? TestName { get; set; }
        public string? Settings { get; set; }
        public TestSettings? ReadSettings() => Settings is null ? null : AppJson.Read<TestSettings>(Settings);
        public ControlledRun? ReadRun() => ActiveRun is null ? null : AppJson.Read<ControlledRun>(ActiveRun);
        public bool IsTerminal => FinishedAt.HasValue || CancelledAt.HasValue;
        public bool IsPrepared => PreparedRevision > 0 && PreparedRevision >= DetailsRevision;
        public RuntimeStatus Status(DateTimeOffset now, TestSettings? settings, ControlledRun? run) =>
            Status(now, settings, run is not null, run?.PausedAt is not null);

        public bool HasRun { get; set; }
        public bool Paused { get; set; }
        public RuntimeStatus Status(DateTimeOffset now, TestSettings? settings, bool hasRun, bool paused) =>
            CancelledAt.HasValue ? RuntimeStatus.Cancelled
            : FinishedAt.HasValue ? RuntimeStatus.Finished
            : EndsAt <= now ? RuntimeStatus.Closing
            : StartsAt > now ? RuntimeStatus.Scheduled
            : !IsPrepared || settings is null ? (StartsAt is null ? RuntimeStatus.Scheduled : RuntimeStatus.Preparing)
            : paused ? RuntimeStatus.Paused
            : settings.Navigation == NavigationMode.SharedAndControlled && !hasRun ? RuntimeStatus.Ready
            : RuntimeStatus.Running;
    }

    public async Task<IReadOnlyList<SessionActivity>> Activity(UserId teacher, Guid? testId, CancellationToken ct) {
        await using var db = await store.Open(ct);
        var rows = await db.QueryAsync<RuntimeRow>(new CommandDefinition("""
            SELECT r.session_id, r.test_version_id, r.session_name, r.starts_at, r.ends_at, r.prepared_revision,
                   r.details_revision, r.finished_at, r.cancelled_at, t.settings::text,
                   r.active_run IS NOT NULL AS has_run, r.active_run->>'pausedAt' IS NOT NULL AS paused,
                   (SELECT coalesce(sum(p.submitted_attempts),0)::int FROM participants p
                    WHERE p.session_id = r.session_id) AS attempts
            FROM session_runtime r LEFT JOIN runtime_tests t ON t.test_version_id = r.test_version_id
            WHERE r.supervisor_id=@Teacher AND r.test_version_id IS NOT NULL
              AND (CAST(@TestId AS uuid) IS NULL OR r.test_version_id=@TestId)
            ORDER BY coalesce(r.finished_at, r.starts_at) DESC NULLS LAST, r.session_id
            """, new { Teacher = teacher.Value, TestId = testId }, cancellationToken: ct));
        var now = time.GetUtcNow();
        return rows.Select(r => new SessionActivity(r.SessionId, r.TestVersionId!.Value, r.SessionName ?? "",
            r.StartsAt, r.FinishedAt, r.Status(now, r.ReadSettings(), r.HasRun, r.Paused), r.Attempts)).ToArray();
    }

    private sealed record ControlledRun(
        Guid RunId,
        int Position,
        bool Accepting,
        DateTimeOffset? PausedAt,
        int[] Revealed,
        VariantSnapshot Variant,
        DateTimeOffset? QuestionDeadline = null
    )
    {
        public bool Accepts(DateTimeOffset now) => Position >= 0 && Accepting && PausedAt is null &&
            (QuestionDeadline is null || QuestionDeadline > now);
    }
    private sealed class ParticipantRow
    {
        public Guid StudentId { get; set; }
        public bool Eligible { get; set; }
        public int AttemptsUsed { get; set; }
        public int SubmittedAttempts { get; set; }
        public Guid? LastRunId { get; set; }
        public Guid? AttemptId { get; set; }
        public bool Connected { get; set; }
        public bool Completed { get; set; }
    }

    private sealed class AttemptRow
    {
        public Guid AttemptId { get; set; }
        public Guid SessionId { get; set; }
        public Guid StudentId { get; set; }
        public Guid? RunId { get; set; }
        public int AttemptNumber { get; set; }
        public DateTimeOffset StartedAt { get; set; }
        public DateTimeOffset? Deadline { get; set; }
        public DateTimeOffset? FinishedAt { get; set; }
        public int Position { get; set; }
        public string Variant { get; set; } = "";
        public byte[] PreloadSecret { get; set; } = [];
        public string? CurrentAnswer { get; set; }
        public bool Admitted { get; set; }
        private Dictionary<Guid, JsonElement>? savedAnswers;
        public VariantSnapshot? Snapshot { get; set; }
        public string Answers { get; set; } = "{}";
        public string QuestionDeadlines { get; set; } = "{}";
        public Dictionary<Guid, DateTimeOffset> ReadDeadlines() =>
            AppJson.Read<Dictionary<Guid, DateTimeOffset>>(QuestionDeadlines);
        public VariantSnapshot ReadVariant() {
            if (Snapshot is not null) return Snapshot;
            var variant = AppJson.Read<VariantSnapshot>(Variant);
            foreach (var question in variant.Questions) ContentRules.RequireValid(question.ContentItems, true);
            return Snapshot = variant;
        }
        public Dictionary<Guid, JsonElement> ReadAnswers() => savedAnswers ??= AppJson.Read<Dictionary<Guid, JsonElement>>(Answers);
    }

    private const string RuntimeColumns = """
        r.session_id,r.test_version_id,r.supervisor_id,r.session_name,r.group_ids,r.student_ids,r.starts_at,r.ends_at,
        r.max_attempts,r.monitoring_enabled,r.obfuscation_enabled,r.block_suspicious_actions,
        r.schedule_revision,r.details_revision,r.prepared_revision,r.roster_revision,r.opened_announced,
        r.state_version,r.finished_at,r.cancelled_at,r.run_number,r.active_run::text,t.name AS test_name,t.settings::text
        """;
    private const string StoredAttemptColumns = """
        attempt_id,session_id,student_id,run_id,attempt_number,started_at,deadline,finished_at,position,variant::text,answers::text
        """;
    private const string AttemptColumns = StoredAttemptColumns + ",question_deadlines::text,preload_secret";
    private const string ParticipantColumns = """
        p.student_id,p.eligible,p.attempts_used,p.last_run_id,a.attempt_id
        """;

    public async Task<ErrOr<RuntimeView>> GetRuntime(Guid session, UserId user, bool teacher, CancellationToken ct, bool omitQuestion = false) {
        await using var db = await store.Open(ct);
        var row = await ReadRuntime(db, null, session, RuntimeLock.None, ct);
        if (row is null) return RuntimeErrors.NotFound;
        return await ReadView(db, null, row, user.Value, teacher, time.GetUtcNow(), ct, omitQuestion);
    }

    public async Task<ErrOr<long>> GetStateVersion(Guid session, UserId user, bool teacher, CancellationToken ct) {
        await using var db = await store.Open(ct);
        var version = await db.QuerySingleOrDefaultAsync<long?>(new CommandDefinition("""
            SELECT r.state_version FROM session_runtime r WHERE r.session_id=@Session AND
            ((@Teacher AND r.supervisor_id=@User) OR (NOT @Teacher AND
              EXISTS(SELECT 1 FROM participants p WHERE p.session_id=r.session_id AND p.student_id=@User
                     AND (p.eligible OR p.attempts_used>0))))
            """, new { Session = session, User = user.Value, Teacher = teacher }, cancellationToken: ct));
        return version is long existing ? new Ok<long>(existing) : RuntimeErrors.NotFound;
    }

    private static async Task<ErrOr<RuntimeView>> ReadView(NpgsqlConnection db, NpgsqlTransaction? tx, RuntimeRow row,
        Guid caller, bool teacher, DateTimeOffset now, CancellationToken ct, bool omitQuestion = false) {
        var settings = row.ReadSettings();
        var run = row.ReadRun();
        var state = row.Status(now, settings, run);
        var duration = settings?.Navigation == NavigationMode.SharedAndControlled ? null : settings?.AttemptDurationSeconds;
        if (teacher) {
            if (row.SupervisorId != caller) return RuntimeErrors.NotFound;
            // Before preparation the teacher can inspect the assignment without opening access to attempts.
            var participants = await db.QueryAsync<ParticipantRow>(new CommandDefinition("""
                WITH assigned AS (
                    SELECT student_id FROM students WHERE @Preview AND group_id=ANY(@GroupIds)
                    UNION
                    SELECT unnest(@StudentIds::uuid[]) WHERE @Preview
                ), roster AS (
                    SELECT p.student_id,p.eligible,p.attempts_used,p.submitted_attempts,p.last_run_id
                    FROM participants p WHERE p.session_id=@SessionId AND NOT @Preview AND (p.eligible OR p.attempts_used>0)
                    UNION ALL
                    SELECT student_id,true,0,0,NULL FROM assigned
                )
                SELECT p.student_id,p.eligible,p.attempts_used,p.submitted_attempts,a.attempt_id,
                  (a.attempt_id IS NULL AND CASE WHEN CAST(@RunId AS uuid) IS NULL THEN p.submitted_attempts>0
                    ELSE p.last_run_id=@RunId END) AS completed,
                  EXISTS(SELECT 1 FROM presence_connections c WHERE c.session_id=@SessionId AND
                         c.student_id=p.student_id AND c.expires_at>@Now AND
                         (CAST(@RunId AS uuid) IS NULL OR EXISTS (SELECT 1 FROM run_admissions a
                           WHERE a.run_id=@RunId AND a.student_id=p.student_id AND p.eligible))) AS connected
                FROM roster p LEFT JOIN attempts a ON a.session_id=@SessionId AND a.student_id=p.student_id AND a.finished_at IS NULL
                ORDER BY p.student_id
                """, new { row.SessionId, row.GroupIds, row.StudentIds, Preview = !row.IsPrepared, Now = now, RunId = run?.RunId },
                tx, cancellationToken: ct));
            var roster = participants.Select(p => new ParticipantView(p.StudentId, p.Connected, p.AttemptId, p.AttemptsUsed,
                p.SubmittedAttempts, p.Eligible)).ToArray();
            var code = run is null ? null : await db.QuerySingleOrDefaultAsync<string>(new CommandDefinition(
                "SELECT join_code FROM runs WHERE run_id=@RunId AND finished_at IS NULL", new { run.RunId }, tx, cancellationToken: ct));
            int? answered = run is { Position: >= 0 }
                ? await db.ExecuteScalarAsync<int>(new CommandDefinition("""
                    SELECT count(*) FROM attempts WHERE session_id=@SessionId AND run_id=@RunId
                        AND jsonb_exists(answers, @QuestionId)
                    """, new { row.SessionId, run.RunId, QuestionId = run.Variant.Questions[run.Position].QuestionId.ToString() },
                    tx, cancellationToken: ct))
                : null;
            return new Ok<RuntimeView>(new(row.SessionId, state, row.StateVersion, settings?.Navigation, roster,
                ViewRun(run, true, state == RuntimeStatus.Running, now, code), null, null,
                false, true, roster.Count(p => p.Connected), now, duration, row.DetailsRevision,
                participants.Count(p => p.Completed), answered));
        }

        var student = await db.QuerySingleOrDefaultAsync<ParticipantRow>(new CommandDefinition($"""
            SELECT {ParticipantColumns} FROM participants p
            LEFT JOIN attempts a ON a.session_id=p.session_id AND a.student_id=p.student_id AND a.finished_at IS NULL
            WHERE p.session_id=@SessionId AND p.student_id=@Caller AND (p.eligible OR p.attempts_used>0)
            """, new { row.SessionId, Caller = caller }, tx, cancellationToken: ct));
        if (student is null) return RuntimeErrors.NotFound;
        int? remaining = row.MaxAttempts.HasValue ? Math.Max(0, row.MaxAttempts.Value - student.AttemptsUsed) : null;
        var managed = settings?.Navigation == NavigationMode.SharedAndControlled;
        var admitted = !managed || (run is not null && student.Eligible &&
            await IsAdmitted(db, tx, row.SessionId, run.RunId, caller, ct));
        var canStart = state == RuntimeStatus.Running && student.Eligible && admitted &&
            (!managed || run is { Position: >= 0 }) &&
            (student.AttemptId.HasValue || (remaining != 0 && (run is null || student.LastRunId != run.RunId)));
        var disclosedRun = student.Eligible && state is RuntimeStatus.Running or RuntimeStatus.Paused ? run : null;
        var count = disclosedRun is not null && admitted
            ? await CountConnected(db, tx, row.SessionId, disclosedRun.RunId, now, ct)
            : 0;
        return new Ok<RuntimeView>(new(row.SessionId, state, row.StateVersion, settings?.Navigation, [],
            ViewRun(disclosedRun, admitted, state == RuntimeStatus.Running, now, null, omitQuestion || row.ObfuscationEnabled),
            admitted ? student.AttemptId : null, remaining, canStart, admitted, count, now, duration, row.DetailsRevision));
    }

    private static RunView? ViewRun(ControlledRun? run, bool admitted, bool inWindow,
        DateTimeOffset now, string? code, bool obfuscationEnabled = false) {
        if (run is null) return null;
        // Obfuscated questions go to students only through their individual attempt.
        var question = admitted && !obfuscationEnabled && run.Position >= 0
            ? ViewQuestion(run.Variant.Questions[run.Position], run.Position, null, run.Revealed.Contains(run.Position))
            : null;
        var deadline = admitted && run.PausedAt is null ? run.QuestionDeadline : null;
        var remaining = admitted && run.PausedAt is DateTimeOffset pause && run.QuestionDeadline is DateTimeOffset cutoff
            ? (int?)Math.Max(0, (int)Math.Ceiling((cutoff - pause).TotalSeconds)) : null;
        return new(run.RunId, run.Position, run.Variant.Questions.Length, inWindow && run.Accepts(now) && admitted,
            run.PausedAt.HasValue, question, code, deadline, run.Revealed.Contains(run.Position), remaining);
    }

    private static QuestionView ViewQuestion(VariantQuestion question, int position, JsonElement? answer, bool showReference) =>
        new(question.QuestionId, position, question.Content, question.MaxScore, question.AnswerPresentation,
            answer, showReference ? question.ExpectedAnswer : null, showReference ? question.Explanation : null, question.ContentItems);

    private enum RuntimeLock { None, Shared, Exclusive }

    private static Task<RuntimeRow?> ReadRuntime(NpgsqlConnection db, NpgsqlTransaction? tx, Guid session,
        RuntimeLock lockMode, CancellationToken ct) {
        var clause = lockMode switch {
            RuntimeLock.Shared => "FOR SHARE OF r",
            RuntimeLock.Exclusive => "FOR UPDATE OF r",
            _ => ""
        };
        return db.QuerySingleOrDefaultAsync<RuntimeRow>(new CommandDefinition($"""
            SELECT {RuntimeColumns}
            FROM session_runtime r LEFT JOIN runtime_tests t USING(test_version_id)
            WHERE r.session_id=@Session {clause}
            """, new { Session = session }, tx, cancellationToken: ct));
    }

    private static async Task WriteRuntime(NpgsqlConnection db, NpgsqlTransaction tx, RuntimeRow row, CancellationToken ct) {
        row.StateVersion++;
        await db.ExecuteAsync(new CommandDefinition("""
            UPDATE session_runtime SET test_version_id=@TestVersionId,supervisor_id=@SupervisorId,
                session_name=@SessionName,group_ids=@GroupIds,student_ids=@StudentIds,starts_at=@StartsAt,
                ends_at=@EndsAt,max_attempts=@MaxAttempts,schedule_revision=@ScheduleRevision,
                monitoring_enabled=@MonitoringEnabled,obfuscation_enabled=@ObfuscationEnabled,block_suspicious_actions=@BlockSuspiciousActions,
                details_revision=@DetailsRevision,prepared_revision=@PreparedRevision,roster_revision=@RosterRevision,
                opened_announced=@OpenedAnnounced,state_version=@StateVersion,finished_at=@FinishedAt,
                cancelled_at=@CancelledAt,run_number=@RunNumber,active_run=CAST(@ActiveRun AS jsonb)
            WHERE session_id=@SessionId
            """, row, tx, cancellationToken: ct));
        await Notify(db, tx, row.SessionId, false, ct, row.StateVersion);
    }

    private static Task Notify(NpgsqlConnection db, NpgsqlTransaction? tx, Guid session, bool teacherOnly, CancellationToken ct, long? version = null) =>
        db.ExecuteAsync(new CommandDefinition("SELECT pg_notify('platform_runtime', @Message)",
            new { Message = session.ToString() + (teacherOnly ? ":teacher" : version is long value ? $":{value}" : ":presence") }, tx, cancellationToken: ct));
}