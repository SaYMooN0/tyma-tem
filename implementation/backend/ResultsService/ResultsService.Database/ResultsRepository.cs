using System.Data;
using Dapper;
using ResultsService.Core;
using Shared.Domain.Errors;
using Shared.Domain.Ids;
using Shared.Infrastructure.Postgres;

namespace ResultsService.Database;

internal sealed class ResultsRepository(PlatformDatabase database, TimeProvider time) : IResultsRepository
{
    private const string AttemptColumns =
        "attempt_id,session_id,student_id,attempt_number,finished_at,grade_version,score,max_score,graded_at";
    private const string AttemptSql = $"SELECT {AttemptColumns} FROM result_attempts";

    private const string SessionSql = """
        SELECT s.session_id, s.session_name, s.test_version_id, s.test_name, s.participant_ids, s.starts_at,
            s.ends_at, s.cancelled_at, s.finished_at, s.visibility::text AS visibility, s.expected_submissions,
            (SELECT count(*)::int FROM result_attempts a
             WHERE a.session_id = s.session_id AND a.finished_at IS NOT NULL) AS received_submissions
        FROM result_sessions s
        """;

    public async Task<ErrOr<SessionResults>> FindSession(SessionId session, UserId teacher, CancellationToken ct) {
        await using var db = await database.Open(ct);
        await using var tx = await db.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var key = new { SessionId = session.Value, TeacherId = teacher.Value };
        var row = await db.QuerySingleOrDefaultAsync<SessionRow>(new CommandDefinition(
            SessionSql + " WHERE s.session_id = @SessionId AND s.supervisor_id = @TeacherId",
            key, tx, cancellationToken: ct));
        if (row is null)
            return ResultsErrors.NotFound;

        var attempts = (await db.QueryAsync<AttemptRow>(new CommandDefinition(
            AttemptSql + " WHERE session_id = @SessionId", key, tx, cancellationToken: ct)))
            .ToLookup(attempt => attempt.StudentId);
        var overrides = (await db.QueryAsync<OverrideRow>(new CommandDefinition(
            "SELECT session_id, student_id, attempt_id FROM result_overrides WHERE session_id = @SessionId",
            key, tx, cancellationToken: ct))).ToDictionary(item => item.StudentId, item => item.AttemptId);
        var ids = row.ParticipantIds.Union(attempts.Select(group => group.Key)).Order().ToArray();
        var groups = (await db.QueryAsync<StudentRow>(new CommandDefinition(
            "SELECT student_id, group_id FROM result_students WHERE student_id = ANY(@Ids)",
            new { Ids = ids }, tx, cancellationToken: ct))).ToDictionary(item => item.StudentId, item => item.GroupId);

        await tx.CommitAsync(ct);
        var participants = ids.Select(id => CreateParticipant(id, groups.GetValueOrDefault(id), attempts[id],
            overrides.TryGetValue(id, out var selected) ? selected : null)).ToArray();
        return new Ok<SessionResults>(new SessionResults(row.ToSession(), participants));
    }

    public async Task<IReadOnlyList<StudentResult>> FindStudent(UserId student, CancellationToken ct) {
        await using var db = await database.Open(ct);
        await using var tx = await db.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var key = new { StudentId = student.Value };
        var sessions = await db.QueryAsync<SessionRow>(new CommandDefinition(SessionSql + """
             WHERE s.participant_ids @> ARRAY[@StudentId]::uuid[]
                OR EXISTS (SELECT 1 FROM result_attempts a
                           WHERE a.student_id = @StudentId AND a.session_id = s.session_id)
             ORDER BY COALESCE(s.finished_at, s.starts_at) DESC NULLS LAST, s.session_id
            """, key, tx, cancellationToken: ct));

        var attempts = (await db.QueryAsync<AttemptRow>(new CommandDefinition(
            $"SELECT {AttemptColumns},question_scores::text FROM result_attempts WHERE student_id = @StudentId",
            key, tx, cancellationToken: ct)))
            .ToLookup(attempt => attempt.SessionId);
        var overrides = (await db.QueryAsync<OverrideRow>(new CommandDefinition(
            "SELECT session_id, student_id, attempt_id FROM result_overrides WHERE student_id = @StudentId",
            key, tx, cancellationToken: ct))).ToDictionary(item => item.SessionId, item => item.AttemptId);
        var group = await db.QuerySingleOrDefaultAsync<string>(new CommandDefinition(
            "SELECT group_id FROM result_students WHERE student_id = @StudentId", key, tx, cancellationToken: ct));

        await tx.CommitAsync(ct);
        return sessions.Select(row => new StudentResult(row.ToSession(),
            CreateParticipant(student.Value, group, attempts[row.SessionId],
                overrides.TryGetValue(row.SessionId, out var selected) ? selected : null))).ToArray();
    }

    public async Task<ErrOr<ResultParticipant>> Select(
        SessionId session, UserId teacher, UserId student, AttemptId attempt, CancellationToken ct) {
        await using var db = await database.Open(ct);
        await using var tx = await db.BeginTransactionAsync(ct);

        var key = new { SessionId = session.Value, TeacherId = teacher.Value, StudentId = student.Value };
        var canView = await db.ExecuteScalarAsync<bool>(new CommandDefinition("""
            SELECT EXISTS (SELECT 1 FROM result_sessions WHERE session_id = @SessionId AND supervisor_id = @TeacherId)
            """, key, tx, cancellationToken: ct));
        if (!canView)
            return ResultsErrors.NotFound;

        var attempts = (await db.QueryAsync<AttemptRow>(new CommandDefinition(AttemptSql + """
             WHERE session_id = @SessionId AND student_id = @StudentId
            """, key, tx, cancellationToken: ct))).ToArray();
        if (!attempts.Any(item => item.AttemptId == attempt.Value && item.GradeVersion is not null &&
                                  item.FinishedAt is not null))
            return ResultsErrors.InvalidSelection;

        await db.ExecuteAsync(new CommandDefinition("""
            INSERT INTO result_overrides (session_id, student_id, attempt_id, changed_by, changed_at)
            VALUES (@SessionId, @StudentId, @AttemptId, @TeacherId, @ChangedAt)
            ON CONFLICT (session_id, student_id) DO UPDATE SET attempt_id = excluded.attempt_id,
                changed_by = excluded.changed_by, changed_at = excluded.changed_at
            WHERE result_overrides.attempt_id IS DISTINCT FROM excluded.attempt_id
            """, new {
            key.SessionId,
            key.StudentId,
            AttemptId = attempt.Value,
            key.TeacherId,
            ChangedAt = time.GetUtcNow().UtcDateTime
        }, tx, cancellationToken: ct));

        var group = await db.QuerySingleOrDefaultAsync<string>(new CommandDefinition(
            "SELECT group_id FROM result_students WHERE student_id = @StudentId", key, tx, cancellationToken: ct));
        await tx.CommitAsync(ct);
        return new Ok<ResultParticipant>(CreateParticipant(student.Value, group, attempts, attempt.Value));
    }

    private static ResultParticipant CreateParticipant(Guid student, string? group, IEnumerable<AttemptRow> attempts, Guid? selected) =>
        new(UserId.Create(student), ReadGroup(group),
            attempts.Select(item => item.ToAttempt()).OrderBy(item => item.Number ?? int.MaxValue)
                .ThenBy(item => item.Id.Value).ToArray(),
            selected is { } id ? AttemptId.Create(id) : null);

    private static GroupId? ReadGroup(string? value) =>
        value is null ? null : GroupId.TryCreate(value, out var group)
            ? group
            : throw new DataException("Invalid student group in the results projection.");
}