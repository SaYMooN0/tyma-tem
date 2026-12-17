using Dapper;
using Npgsql;
using Shared.Auth;
using Shared.Domain.Errors;
using Shared.Domain.Ids;
using Shared.Domain.Serialization;
using Shared.Domain.Tests;
using Shared.Domain.Users;
using Shared.Infrastructure.Kafka;
using Shared.Infrastructure.Postgres;
using Shared.IntegrationEvents;
using Shared.WebApplication.Results;
using Shared.WebApplication.TestStorage;
using Shared.WebApplication;

namespace TestTakingService.Database;

internal sealed partial class PostgresRuntime
{
    public Task Apply(IntegrationEvent message, NpgsqlConnection db, NpgsqlTransaction tx, CancellationToken ct) => message switch {
        NewUserAdded evt => ApplyStudent(db, tx, evt, ct),
        TestCreated evt => ApplyCreated(db, tx, evt, ct),
        SessionScheduled evt => ApplyScheduled(db, tx, evt, ct),
        SessionPreparationRequested evt => ApplyPreparation(db, tx, evt, ct),
        SessionTimeChanged evt => ApplyTimeChanged(db, tx, evt, ct),
        SessionCancelled evt => ApplyCancelled(db, tx, evt, ct),
        SessionFinishRequested evt => ApplyFinishRequested(db, tx, evt, ct),
        _ => Task.CompletedTask
    };

    private async Task ApplyStudent(NpgsqlConnection db, NpgsqlTransaction tx, NewUserAdded message, CancellationToken ct) {
        if (message.Role != UserRole.Student || !GroupId.TryCreate(message.GroupId, out var group)) return;
        await LockGroups(db, tx, [group.Value], ct);
        var added = await db.ExecuteAsync(new CommandDefinition("""
            INSERT INTO students(student_id,group_id) VALUES(@UserId,@GroupId)
            ON CONFLICT(student_id) DO NOTHING
            """, new { message.UserId, GroupId = group.Value }, tx, cancellationToken: ct));
        if (added == 0) return;

        var sessions = await db.QueryAsync<Guid>(new CommandDefinition("""
            SELECT session_id FROM session_runtime WHERE prepared_revision>0 AND finished_at IS NULL
                AND cancelled_at IS NULL AND group_ids @> ARRAY[@GroupId]::text[]
            ORDER BY session_id
            """, new { GroupId = group.Value }, tx, cancellationToken: ct));
        foreach (var session in sessions) {
            var row = await ReadRuntime(db, tx, session, RuntimeLock.Exclusive, ct);
            if (row is null || row.IsTerminal || !row.IsPrepared || !row.GroupIds.Contains(group.Value)) continue;
            await ProjectRoster(db, tx, row, ct);
            await WriteRuntime(db, tx, row, ct);
        }
    }

    private async Task ApplyCreated(NpgsqlConnection db, NpgsqlTransaction tx, TestCreated message, CancellationToken ct) {
        var inserted = await db.ExecuteAsync(new CommandDefinition("""
            INSERT INTO runtime_tests(test_version_id,name,settings) VALUES(@TestVersionId,@Name,CAST(@Settings AS jsonb))
            ON CONFLICT(test_version_id) DO NOTHING
            """, new { TestVersionId = message.TestId.Value, message.Name, Settings = AppJson.Write(message.Settings) }, tx, cancellationToken: ct));
        if (inserted == 0) return;

        var sessions = await db.QueryAsync<Guid>(new CommandDefinition("""
            SELECT session_id FROM session_runtime WHERE test_version_id=@TestVersionId AND prepared_revision>0
            ORDER BY session_id
            """, new { TestVersionId = message.TestId.Value }, tx, cancellationToken: ct));
        foreach (var session in sessions) {
            var row = await ReadRuntime(db, tx, session, RuntimeLock.Exclusive, ct);
            if (row is null || row.TestVersionId != message.TestId.Value) continue;
            await ProjectRoster(db, tx, row, ct);
            await WriteRuntime(db, tx, row, ct);
        }
    }

    private async Task ApplyScheduled(NpgsqlConnection db, NpgsqlTransaction tx, SessionScheduled message, CancellationToken ct) {
        var row = await EnsureRuntime(db, tx, message.SessionId, ct);
        var revision = message.SessionRevision;
        if (revision < row.DetailsRevision) return;

        SetDetails(row, revision, message.TestId.Value, message.SupervisorId, message.SessionName, message.GroupIds,
            message.StudentIds, message.MaxAttempts, message.MonitoringEnabled, message.ObfuscationEnabled, message.BlockSuspiciousActions);
        ApplyTime(row, revision, message.StartsAt, message.EndsAt);
        await WriteRuntime(db, tx, row, ct);
    }

    private async Task ApplyPreparation(NpgsqlConnection db, NpgsqlTransaction tx, SessionPreparationRequested message, CancellationToken ct) {
        await LockGroups(db, tx, message.GroupIds, ct);
        var row = await EnsureRuntime(db, tx, message.SessionId, ct);
        var revision = message.SessionRevision;
        if (revision <= row.PreparedRevision || revision < row.DetailsRevision) return;

        SetDetails(row, revision, message.TestId.Value, message.SupervisorId, message.SessionName, message.GroupIds,
            message.StudentIds, message.MaxAttempts, message.MonitoringEnabled, message.ObfuscationEnabled, message.BlockSuspiciousActions);
        ApplyTime(row, revision, message.StartsAt, message.EndsAt);
        row.PreparedRevision = revision;
        // TestCreated can lead schedule events, and the previous read joined the old version.
        row.TestName = await db.QuerySingleOrDefaultAsync<string>(new CommandDefinition("""
            SELECT name FROM runtime_tests WHERE test_version_id=@TestVersionId
            """, new { TestVersionId = message.TestId.Value }, tx, cancellationToken: ct));
        await ProjectRoster(db, tx, row, ct);
        await WriteRuntime(db, tx, row, ct);
    }

    private async Task ApplyTimeChanged(NpgsqlConnection db, NpgsqlTransaction tx, SessionTimeChanged message, CancellationToken ct) {
        var row = await EnsureRuntime(db, tx, message.SessionId, ct);
        if (row.IsTerminal || message.SessionRevision <= row.ScheduleRevision) return;
        ApplyTime(row, message.SessionRevision, message.StartsAt, message.EndsAt);
        await WriteRuntime(db, tx, row, ct);
    }

    private async Task ApplyCancelled(NpgsqlConnection db, NpgsqlTransaction tx, SessionCancelled message, CancellationToken ct) {
        var row = await EnsureRuntime(db, tx, message.SessionId, ct);
        if (row.IsTerminal || message.SessionRevision < row.ScheduleRevision) return;
        row.ScheduleRevision = message.SessionRevision;
        row.CancelledAt = message.CancelledAt.ToUniversalTime();
        await FinishOpenAttempts(db, tx, row, null, row.CancelledAt.Value, ct);
        await CloseActiveRun(db, tx, row, row.CancelledAt.Value, ct);
        row.ActiveRun = null;
        await WriteRuntime(db, tx, row, ct);
    }

    private async Task ApplyFinishRequested(NpgsqlConnection db, NpgsqlTransaction tx, SessionFinishRequested message, CancellationToken ct) {
        var row = await EnsureRuntime(db, tx, message.SessionId, ct);
        if (row.IsTerminal || message.SessionRevision < row.ScheduleRevision) return;

        await FinishOpenAttempts(db, tx, row, null, message.CutoffAt.ToUniversalTime(), ct);
        await CloseActiveRun(db, tx, row, message.CutoffAt.ToUniversalTime(), ct);
        // The worker can run after a scheduled or manual cutoff. Keep the actual boundary.
        await db.ExecuteAsync(new CommandDefinition("""
            UPDATE session_runtime SET submission_cutoff=@CutoffAt WHERE session_id=@SessionId
            """, new { message.SessionId, CutoffAt = message.CutoffAt.ToUniversalTime() }, tx, cancellationToken: ct));
        row.FinishedAt = time.GetUtcNow();
        row.ActiveRun = null;
        row.ScheduleRevision = Math.Max(row.ScheduleRevision, message.SessionRevision);
        await WriteRuntime(db, tx, row, ct);
        var count = await db.ExecuteScalarAsync<int>(new CommandDefinition("""
            SELECT coalesce(sum(submitted_attempts),0)::int FROM participants WHERE session_id=@SessionId
            """, row, tx, cancellationToken: ct));
        await Outbox.Add(db, tx, TopicNames.SessionFinished, row.SessionId,
            new SessionFinished(row.SessionId, row.FinishedAt.Value, count), ct);
    }

    private static void SetDetails(RuntimeRow row, int revision, Guid version, Guid supervisor, string name, string[] groups,
        Guid[] students, int? limit, bool monitoringEnabled, bool obfuscationEnabled, bool blockSuspiciousActions) {
        row.DetailsRevision = revision;
        row.TestVersionId = version;
        row.SupervisorId = supervisor;
        row.SessionName = name;
        row.GroupIds = groups;
        row.StudentIds = students;
        row.MaxAttempts = limit;
        row.MonitoringEnabled = monitoringEnabled;
        row.ObfuscationEnabled = obfuscationEnabled;
        row.BlockSuspiciousActions = blockSuspiciousActions;
    }

    private static void ApplyTime(RuntimeRow row, int revision, DateTimeOffset? start, DateTimeOffset? end) {
        if (revision < row.ScheduleRevision) return;
        if (row.StartsAt != start) row.OpenedAnnounced = false;
        row.ScheduleRevision = revision;
        row.StartsAt = start?.ToUniversalTime();
        row.EndsAt = end?.ToUniversalTime();
    }

    private static async Task ProjectRoster(NpgsqlConnection db, NpgsqlTransaction tx, RuntimeRow row, CancellationToken ct) {
        if (row.TestVersionId is not Guid version || row.SupervisorId is not Guid supervisor || row.SessionName is not string name)
            return;

        await db.ExecuteAsync(new CommandDefinition("""
            WITH assigned(student_id) AS (
                SELECT student_id FROM students WHERE group_id=ANY(@GroupIds)
                UNION
                SELECT unnest(@StudentIds::uuid[])
            ), additions AS (
                INSERT INTO participants(session_id,student_id,eligible)
                SELECT @SessionId,student_id,true FROM assigned ORDER BY student_id
                ON CONFLICT(session_id,student_id) DO UPDATE SET eligible=true WHERE NOT participants.eligible
            )
            UPDATE participants p SET eligible=false WHERE p.session_id=@SessionId AND p.eligible
                AND NOT EXISTS(SELECT 1 FROM assigned a WHERE a.student_id=p.student_id)
            """, row, tx, cancellationToken: ct));
        var participants = await db.QueryAsync<Guid>(new CommandDefinition("""
            SELECT student_id FROM participants WHERE session_id=@SessionId AND (eligible OR attempts_used>0) ORDER BY student_id
            """, row, tx, cancellationToken: ct));
        row.RosterRevision = Math.Max(row.DetailsRevision, row.RosterRevision + 1);
        await Outbox.Add(db, tx, TopicNames.SessionUpdated, row.SessionId, new SessionParticipantsListChanged(
            row.SessionId, row.RosterRevision, TestId.Create(version), supervisor, name, row.TestName, row.GroupIds,
            participants.ToArray(), row.StartsAt, row.EndsAt), ct);
    }

    private static async Task LockGroups(NpgsqlConnection db, NpgsqlTransaction tx, string[] groups, CancellationToken ct) {
        // Registration and preparation must see one another even when different Kafka partitions are projected by two replicas.
        foreach (var group in groups.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
            await db.ExecuteAsync(new CommandDefinition("SELECT pg_advisory_xact_lock(hashtext(@Group), 438213)",
                new { Group = group }, tx, cancellationToken: ct));
    }

    private static async Task<RuntimeRow> EnsureRuntime(NpgsqlConnection db, NpgsqlTransaction tx, Guid session, CancellationToken ct) {
        await db.ExecuteAsync(new CommandDefinition("""
            INSERT INTO session_runtime(session_id) VALUES(@Session) ON CONFLICT(session_id) DO NOTHING
            """, new { Session = session }, tx, cancellationToken: ct));
        return await ReadRuntime(db, tx, session, RuntimeLock.Exclusive, ct)
            ?? throw new InvalidOperationException("Session runtime root is unavailable after upsert.");
    }
}