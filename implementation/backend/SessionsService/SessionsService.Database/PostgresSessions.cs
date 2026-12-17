using Dapper;
using Npgsql;
using SessionsService.Core;
using Shared.Domain.Errors;
using Shared.Domain.Ids;
using Shared.Domain.Serialization;
using Shared.Domain.Tests;
using Shared.Infrastructure.Postgres;
using Shared.IntegrationEvents;

namespace SessionsService.Database;

internal sealed partial class PostgresSessions(PlatformDatabase store, TimeProvider time) : ISessions, ISessionProjection
{
    private sealed class Row
    {
        public Guid SessionId { get; set; }
        public Guid TestVersionId { get; set; }
        public Guid SupervisorId { get; set; }
        public string? TestName { get; set; }
        public string? Navigation { get; set; }
        public string Name { get; set; } = "";
        public string[] GroupIds { get; set; } = [];
        public Guid[] StudentIds { get; set; } = [];
        public DateTimeOffset? StartsAt { get; set; }
        public DateTimeOffset? EndsAt { get; set; }
        public int? MaxAttempts { get; set; }
        public bool MonitoringEnabled { get; set; }
        public bool ObfuscationEnabled { get; set; }
        public bool BlockSuspiciousActions { get; set; }
        public string ResultVisibility { get; set; } = "";
        public int Revision { get; set; }
        public int? PreparationRequestedRevision { get; set; }
        public bool ManuallyStarted { get; set; }
        public string Status { get; set; } = nameof(SessionStatus.Open);
        public DateTimeOffset? ClosureAt { get; set; }
        public DateTimeOffset? FirstGroupAt { get; set; }

        public SessionDetails Details(DateTimeOffset now, bool teacher = true) {
            var status = Enum.Parse<SessionStatus>(Status);
            return new(SessionId, TestId.Create(TestVersionId), SupervisorId, Name,
                teacher ? GroupIds : [], teacher ? StudentIds : [],
                AsTime(StartsAt), AsTime(EndsAt), MaxAttempts, AppJson.Read<ResultVisibility>(ResultVisibility),
                Revision, status, status == SessionStatus.Finished ? ClosureAt : null,
                Navigation is null ? null : Enum.Parse<NavigationMode>(Navigation), TestName,
                MonitoringEnabled, ObfuscationEnabled,
                SessionTimes.OptionsLocked(status, ManuallyStarted, StartsAt, EndsAt, now), BlockSuspiciousActions);
        }

        private static SessionTime AsTime(DateTimeOffset? at) =>
            at.HasValue ? new(SessionTimeMode.Scheduled, at) : new(SessionTimeMode.Manual);
    }

    private const string Columns = """
        session_id,test_version_id,supervisor_id,name,group_ids,student_ids,starts_at,ends_at,max_attempts,
        result_visibility::text,revision,preparation_requested_revision,manually_started,status,closure_at,
        test_name,navigation,monitoring_enabled,obfuscation_enabled,block_suspicious_actions
        """;
    private const string Access = """
        ((@Teacher AND supervisor_id=@User) OR (NOT @Teacher AND (student_ids @> ARRAY[@User]::uuid[]
        OR (@Group IS NOT NULL AND group_ids @> ARRAY[@Group]::text[]))))
        """;

    public async Task<bool> HasOpenSessions(TestId testId, CancellationToken ct) {
        await using var db = await store.Open(ct);
        return await db.ExecuteScalarAsync<bool>(new CommandDefinition("""
            SELECT EXISTS (SELECT 1 FROM sessions WHERE test_version_id=@Id AND status IN ('Open','FinishRequested'))
            """, new { Id = testId.Value }, cancellationToken: ct));
    }

    public async Task<IReadOnlyList<TestId>> MissingCatalogEntries(CancellationToken ct) {
        await using var db = await store.Open(ct);
        var ids = await db.QueryAsync<Guid>(new CommandDefinition(
            "SELECT DISTINCT test_version_id FROM sessions WHERE test_name IS NULL", cancellationToken: ct));
        return ids.Select(TestId.Create).ToArray();
    }

    public async Task FillCatalogEntry(TestId testId, string name, NavigationMode navigation, CancellationToken ct) {
        await using var db = await store.Open(ct);
        await db.ExecuteAsync(new CommandDefinition("""
            UPDATE sessions SET test_name=@Name, navigation=@Navigation
            WHERE test_version_id=@Id AND test_name IS NULL
            """, new { Id = testId.Value, Name = name, Navigation = navigation.ToString() },
            cancellationToken: ct));
    }

    public async Task<IReadOnlyList<SessionDetails>> List(UserId caller, bool teacher, GroupId? group, TestId? testId,
        DateTimeOffset? from, DateTimeOffset? to, CancellationToken ct) {
        await using var db = await store.Open(ct);
        var rows = await db.QueryAsync<Row>(new CommandDefinition($"""
            SELECT {Columns} FROM sessions WHERE {Access}
            AND (CAST(@TestId AS uuid) IS NULL OR test_version_id=@TestId)
            AND (CAST(@From AS timestamptz) IS NULL OR ends_at IS NULL OR ends_at>=@From)
            AND (CAST(@To AS timestamptz) IS NULL OR starts_at IS NULL OR starts_at<=@To)
            ORDER BY starts_at NULLS FIRST,session_id
            """, new { User = caller.Value, Teacher = teacher, Group = group?.Value, TestId = testId?.Value, From = from, To = to },
            cancellationToken: ct));
        var now = time.GetUtcNow();
        return rows.Select(row => row.Details(now, teacher)).ToArray();
    }

    public async Task<ErrOr<SessionDetails>> Find(SessionId sessionId, UserId caller, bool teacher, GroupId? group, CancellationToken ct) {
        await using var db = await store.Open(ct);
        var row = await db.QuerySingleOrDefaultAsync<Row>(new CommandDefinition($"""
            SELECT {Columns} FROM sessions WHERE session_id=@Id AND {Access}
            """, new { Id = sessionId.Value, User = caller.Value, Teacher = teacher, Group = group?.Value }, cancellationToken: ct));
        if (row is null) return SessionErrors.NotFound;
        return new Ok<SessionDetails>(row.Details(time.GetUtcNow(), teacher));
    }

    public async Task<ErrOr<SessionDetails>> Create(NewSession request, UserId supervisor,
        Func<Task<SessionTest?>> getTest, CancellationToken ct) {
        var now = time.GetUtcNow();
        var errors = SessionErrors.ValidateAssignment(request.GroupIds, request.StudentIds, request.MaxAttempts);
        if (errors.Count > 0) return SessionErrors.Invalid(errors);
        if (!SessionTimes.IsChronological(request.Start, request.End, now)) return SessionErrors.InvalidSchedule;
        await using var db = await store.Open(ct);
        await using var tx = await db.BeginTransactionAsync(ct);
        await TestVersionLock.Acquire(db, tx, request.TestId, ct);
        var test = await getTest();
        if (test is null) return SessionErrors.TestUnavailable;
        var projected = await db.QuerySingleOrDefaultAsync<string>(new CommandDefinition(
            "SELECT settings::text FROM published_test_settings WHERE test_version_id=@TestId",
            new { TestId = request.TestId.Value }, tx, cancellationToken: ct));
        var settingsAtCreation = projected is null ? test.Settings : AppJson.Read<TestSettings>(projected);
        var row = new Row {
            SessionId = Guid.NewGuid(), TestVersionId = request.TestId.Value, SupervisorId = supervisor.Value,
            TestName = test.Name, Navigation = settingsAtCreation.Navigation.ToString(),
            FirstGroupAt = request.GroupIds.Length > 0 ? now : null,
            Name = request.Name, GroupIds = request.GroupIds, StudentIds = request.StudentIds, StartsAt = request.Start.At,
            EndsAt = request.End.At, MaxAttempts = request.MaxAttempts, Revision = 1,
            MonitoringEnabled = request.MonitoringEnabled, ObfuscationEnabled = request.ObfuscationEnabled,
            BlockSuspiciousActions = request.BlockSuspiciousActions,
            ResultVisibility = AppJson.Write(settingsAtCreation.EffectiveResultVisibility)
        };

        await db.ExecuteAsync(new CommandDefinition("""
            INSERT INTO sessions(session_id,test_version_id,supervisor_id,name,group_ids,student_ids,starts_at,
                                 ends_at,max_attempts,result_visibility,revision,test_name,navigation,
                                 monitoring_enabled,obfuscation_enabled,block_suspicious_actions,first_group_at)
            VALUES(@SessionId,@TestVersionId,@SupervisorId,@Name,@GroupIds,@StudentIds,@StartsAt,
                   @EndsAt,@MaxAttempts,CAST(@ResultVisibility AS jsonb),@Revision,@TestName,@Navigation,
                   @MonitoringEnabled,@ObfuscationEnabled,@BlockSuspiciousActions,@FirstGroupAt)
            """, row, tx, cancellationToken: ct));
        await Schedule(db, tx, row, ct);
        if (row.StartsAt <= now + TimeSpan.FromMinutes(2)) await RequestPreparation(db, tx, row, ct);
        await tx.CommitAsync(ct);
        return new Ok<SessionDetails>(row.Details(time.GetUtcNow()));
    }

    public async Task<ErrOr<SessionDetails>> Update(SessionId sessionId, UserId supervisor, SessionChanges changes, CancellationToken ct) {
        await using var db = await store.Open(ct);
        await using var tx = await db.BeginTransactionAsync(ct);
        var row = await LockOwned(db, tx, sessionId, supervisor, ct);
        if (row is null) return SessionErrors.NotFound;
        if (row.Status != nameof(SessionStatus.Open)) return SessionErrors.AlreadyClosed;
        var now = time.GetUtcNow();
        var details = row.Details(now);
        var start = changes.Start ?? details.Start;
        var end = changes.End ?? details.End;
        if (!SessionTimes.IsChronological(start, end, now) || row.EndsAt <= now)
            return SessionErrors.InvalidSchedule;

        var name = changes.Name ?? row.Name;
        var groups = changes.GroupIds ?? row.GroupIds;
        var students = changes.StudentIds ?? row.StudentIds;
        var maxAttempts = changes.AttemptLimit is { } limit ? limit.Value : row.MaxAttempts;
        var monitoring = changes.MonitoringEnabled ?? row.MonitoringEnabled;
        var blockSuspiciousActions = changes.BlockSuspiciousActions ?? row.BlockSuspiciousActions;
        var obfuscation = changes.ObfuscationEnabled ?? row.ObfuscationEnabled;
        var errors = SessionErrors.ValidateAssignment(groups, students, maxAttempts);
        if (errors.Count > 0) return SessionErrors.Invalid(errors);

        var optionsChanged = start.At != row.StartsAt || maxAttempts != row.MaxAttempts ||
            monitoring != row.MonitoringEnabled || obfuscation != row.ObfuscationEnabled || blockSuspiciousActions != row.BlockSuspiciousActions;
        if (optionsChanged && details.OptionsLocked) return SessionErrors.OptionsLocked;
        if (!optionsChanged && name == row.Name && row.GroupIds.SequenceEqual(groups) &&
            row.StudentIds.SequenceEqual(students) && end.At == row.EndsAt)
            return new Ok<SessionDetails>(details);

        row.Name = name;
        if (row.GroupIds.Length == 0 && groups.Length > 0) row.FirstGroupAt = now;
        row.GroupIds = groups;
        row.StudentIds = students;
        row.MaxAttempts = maxAttempts;
        row.MonitoringEnabled = monitoring;
        row.ObfuscationEnabled = obfuscation;
        row.BlockSuspiciousActions = blockSuspiciousActions;
        row.StartsAt = start.At;
        row.EndsAt = end.At;
        row.Revision++;
        await db.ExecuteAsync(new CommandDefinition("""
            UPDATE sessions SET name=@Name,group_ids=@GroupIds,student_ids=@StudentIds,starts_at=@StartsAt,
                first_group_at=COALESCE(first_group_at,@FirstGroupAt),
                ends_at=@EndsAt,revision=@Revision,max_attempts=@MaxAttempts,
                monitoring_enabled=@MonitoringEnabled,obfuscation_enabled=@ObfuscationEnabled,block_suspicious_actions=@BlockSuspiciousActions
            WHERE session_id=@SessionId
            """, row, tx, cancellationToken: ct));
        await Outbox.Add(db, tx, TopicNames.SessionUpdated, row.SessionId,
            new SessionTimeChanged(row.SessionId, row.Revision, row.StartsAt, row.EndsAt), ct);
        if (row.ManuallyStarted || row.StartsAt <= now + TimeSpan.FromMinutes(2))
            await RequestPreparation(db, tx, row, ct);
        else
            await Schedule(db, tx, row, ct);
        await tx.CommitAsync(ct);
        return new Ok<SessionDetails>(row.Details(time.GetUtcNow()));
    }

    public async Task<ErrOr<SessionDetails>> Command(SessionId sessionId, UserId supervisor, SessionCommand command, CancellationToken ct) {
        await using var db = await store.Open(ct);
        await using var tx = await db.BeginTransactionAsync(ct);
        var row = await LockOwned(db, tx, sessionId, supervisor, ct);
        if (row is null) return SessionErrors.NotFound;
        if ((command == SessionCommand.Finish && row.Status is nameof(SessionStatus.FinishRequested) or nameof(SessionStatus.Finished))
            || (command == SessionCommand.Cancel && row.Status == nameof(SessionStatus.Cancelled)))
            return new Ok<SessionDetails>(row.Details(time.GetUtcNow()));
        if (row.Status != nameof(SessionStatus.Open)) return SessionErrors.AlreadyClosed;

        var now = time.GetUtcNow();
        if (command == SessionCommand.Start) {
            if (row.StartsAt.HasValue) return SessionErrors.NotManual;
            if (row.EndsAt <= now) return SessionErrors.AlreadyClosed;
            if (!row.ManuallyStarted) {
                row.ManuallyStarted = true;
                await RequestPreparation(db, tx, row, ct);
            }
        }
        else if (command == SessionCommand.Cancel) {
            row.Status = nameof(SessionStatus.Cancelled);
            row.ClosureAt = now;
            row.Revision++;
            await WriteClosure(db, tx, row, ct);
            await Outbox.Add(db, tx, TopicNames.SessionUpdated, row.SessionId,
                new SessionCancelled(row.SessionId, row.Revision, now), ct);
        }
        else {
            if (row.PreparationRequestedRevision != row.Revision)
                await RequestPreparation(db, tx, row, ct);
            await RequestFinish(db, tx, row, now, ct);
        }
        await tx.CommitAsync(ct);
        return new Ok<SessionDetails>(row.Details(time.GetUtcNow()));
    }

    public async Task ProcessClock(CancellationToken ct) {
        var now = time.GetUtcNow();
        await using var db = await store.Open(ct);
        await using var tx = await db.BeginTransactionAsync(ct);
        var due = await db.QueryAsync<Row>(new CommandDefinition($"""
            SELECT {Columns} FROM sessions
            WHERE status='Open' AND (ends_at<=@Now OR (
                preparation_requested_revision IS DISTINCT FROM revision AND starts_at<=@PrepareAt))
            ORDER BY least(starts_at,ends_at),session_id LIMIT 50 FOR UPDATE SKIP LOCKED
            """, new { Now = now, PrepareAt = now + TimeSpan.FromMinutes(2) }, tx, cancellationToken: ct));
        foreach (var row in due) {
            if (row.PreparationRequestedRevision != row.Revision)
                await RequestPreparation(db, tx, row, ct);
            if (row.EndsAt <= now)
                await RequestFinish(db, tx, row, now, ct);
        }
        await tx.CommitAsync(ct);
    }

    public Task ApplyCreated(NpgsqlConnection db, NpgsqlTransaction tx, TestCreated e, CancellationToken ct) =>
        db.ExecuteAsync(new CommandDefinition("""
            INSERT INTO published_test_settings(test_version_id,settings,draft_id,author_id,test_name,
                draft_created_at,published_at,first_question_count,first_bank_count)
            VALUES(@TestId,CAST(@Settings AS jsonb),@DraftId,@AuthorId,@Name,
                @DraftCreatedAt,@PublishedAt,@FirstQuestionCount,@FirstBankCount)
            ON CONFLICT(test_version_id) DO NOTHING
            """, new {
            TestId = e.TestId.Value, Settings = AppJson.Write(e.Settings), DraftId = e.DraftTestId.Value,
            e.AuthorId, e.Name, e.DraftCreatedAt, e.PublishedAt, e.FirstQuestionCount, e.FirstBankCount
        }, tx, cancellationToken: ct));

    public Task ApplyFinished(NpgsqlConnection db, NpgsqlTransaction tx, SessionFinished e, CancellationToken ct) =>
        db.ExecuteAsync(new CommandDefinition("""
            UPDATE sessions SET status='Finished',closure_at=@FinishedAt
            WHERE session_id=@SessionId AND status='FinishRequested'
            """, e, tx, cancellationToken: ct));

    private static Task<Row?> LockOwned(NpgsqlConnection db, NpgsqlTransaction tx, SessionId session, UserId supervisor,
        CancellationToken ct) => db.QuerySingleOrDefaultAsync<Row>(new CommandDefinition($"""
            SELECT {Columns} FROM sessions WHERE session_id=@SessionId AND supervisor_id=@Supervisor FOR UPDATE
            """, new { SessionId = session.Value, Supervisor = supervisor.Value }, tx, cancellationToken: ct));

    private static Task Schedule(NpgsqlConnection db, NpgsqlTransaction tx, Row row, CancellationToken ct) =>
        Outbox.Add(db, tx, TopicNames.SessionUpdated, row.SessionId, new SessionScheduled(row.SessionId,
            row.Revision, TestId.Create(row.TestVersionId), row.SupervisorId, row.Name, row.GroupIds, row.StudentIds, row.StartsAt,
            row.EndsAt, row.MaxAttempts, row.MonitoringEnabled, row.ObfuscationEnabled, row.BlockSuspiciousActions), ct);

    private static async Task RequestPreparation(NpgsqlConnection db, NpgsqlTransaction tx, Row row, CancellationToken ct) {
        row.PreparationRequestedRevision = row.Revision;
        await db.ExecuteAsync(new CommandDefinition("""
            UPDATE sessions SET preparation_requested_revision=@Revision,manually_started=@ManuallyStarted
            WHERE session_id=@SessionId
            """, row, tx, cancellationToken: ct));
        await Outbox.Add(db, tx, TopicNames.SessionUpdated, row.SessionId,
            new SessionPreparationRequested(row.SessionId, row.Revision, TestId.Create(row.TestVersionId), row.SupervisorId, row.Name,
                row.GroupIds, row.StudentIds, row.StartsAt, row.EndsAt, row.MaxAttempts,
                AppJson.Read<ResultVisibility>(row.ResultVisibility),
                row.MonitoringEnabled, row.ObfuscationEnabled, row.BlockSuspiciousActions), ct);
    }

    private static async Task RequestFinish(NpgsqlConnection db, NpgsqlTransaction tx, Row row, DateTimeOffset now, CancellationToken ct) {
        var scheduled = row.EndsAt is { } end && end <= now;
        row.Status = nameof(SessionStatus.FinishRequested);
        row.ClosureAt = scheduled ? row.EndsAt : now;
        await WriteClosure(db, tx, row, ct);
        await Outbox.Add(db, tx, TopicNames.SessionFinished, row.SessionId,
            new SessionFinishRequested(row.SessionId, row.Revision, row.ClosureAt!.Value,
                scheduled ? SessionFinishReason.Scheduled : SessionFinishReason.Manual), ct);
    }

    private static Task WriteClosure(NpgsqlConnection db, NpgsqlTransaction tx, Row row, CancellationToken ct) =>
        db.ExecuteAsync(new CommandDefinition("""
            UPDATE sessions SET status=@Status,closure_at=@ClosureAt,revision=@Revision WHERE session_id=@SessionId
            """, row, tx, cancellationToken: ct));
}