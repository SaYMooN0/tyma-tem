using System.Data.Common;
using System.Data;
using Dapper;
using MonitoringService.Core;
using Shared.Domain.Errors;
using Shared.Domain.Ids;

namespace MonitoringService.Database;

internal sealed partial class PostgresMonitoringRepository
{
    public async Task<ErrOr<AttemptLog>> GetAttempt(
        AttemptId attempt, UserId supervisor, int offset, int limit, CancellationToken ct) {
        const string findAttempt = """
            SELECT a.attempt_id AS "AttemptId", a.session_id AS "SessionId", a.student_id AS "StudentId",
                   a.finished_at AS "FinishedAt", a.gather_after AS "GatherAfter", a.gathered_at AS "GatheredAt",
                   a.log_status AS "LogStatus", a.event_count AS "EventCount", a.started_at AS "StartedAt"
            FROM monitored_attempts a
            JOIN monitored_sessions s ON a.session_id = s.session_id
            WHERE a.attempt_id = @AttemptId AND s.supervisor_id = @SupervisorId
            """;

        await using var connection = await database.Open(ct);
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var row = await connection.QuerySingleOrDefaultAsync<AttemptRow>(new CommandDefinition(findAttempt, new {
            AttemptId = attempt.Value,
            SupervisorId = supervisor.Value
        }, transaction, cancellationToken: ct));

        if (row is null)
            return MonitoringErrors.NotFound;

        var signals = await ReadSignals(transaction, row.SessionId, row.AttemptId, offset, limit, ct);
        var samples = await connection.QueryAsync<PresencePoint>(new CommandDefinition("""
            SELECT page_instance_id,sequence,visible,focused,received_at AS at
            FROM presence_points WHERE attempt_id=@AttemptId
            """, new { row.AttemptId }, transaction, cancellationToken: ct));
        await transaction.CommitAsync(ct);
        var now = clock.GetUtcNow();
        var presence = Presence.Calculate(samples, row.StartedAt ?? row.FinishedAt ?? now, row.FinishedAt, now);
        return new Ok<AttemptLog>(new(row.ToSummary(), signals, row.StartedAt, presence));
    }

    public async Task<ErrOr<SignalPage>> GetSession(
        SessionId session, UserId supervisor, int offset, int limit, CancellationToken ct,
        DateTimeOffset? after = null, int? known = null) {
        const string access = """
            SELECT EXISTS (
                SELECT 1 FROM monitored_sessions WHERE session_id = @SessionId AND supervisor_id = @SupervisorId
            )
            """;

        await using var connection = await database.Open(ct);
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var sessionId = session.Value;
        var allowed = await connection.ExecuteScalarAsync<bool>(new CommandDefinition(access, new {
            SessionId = sessionId,
            SupervisorId = supervisor.Value
        }, transaction, cancellationToken: ct));

        if (!allowed)
            return MonitoringErrors.NotFound;

        // Browser timestamps can arrive out of order. Synchronize by server receipt time and
        // discard the cursor if a concurrent commit or a completed attempt changed the prefix.
        var since = after?.ToUniversalTime();
        if (since.HasValue) {
            var count = await connection.ExecuteScalarAsync<long>(new CommandDefinition("""
                SELECT count(*) FROM monitored_attempts a JOIN monitoring_events e USING(attempt_id)
                WHERE a.session_id=@SessionId AND e.received_at<=@Since
                  AND (a.finished_at IS NULL OR e.occurred_at<=a.finished_at)
                """, new { SessionId = sessionId, Since = since }, transaction, cancellationToken: ct));
            if (count != known) since = null;
        }
        var signals = await ReadSignals(transaction, sessionId, null, offset, limit, ct, since);
        await transaction.CommitAsync(ct);
        return new Ok<SignalPage>(signals);
    }

    private static async Task<SignalPage> ReadSignals(
        DbTransaction transaction, Guid sessionId, Guid? attemptId, int offset, int limit, CancellationToken ct, DateTimeOffset? since = null) {
        var scopeFilter = attemptId.HasValue ? "a.attempt_id = @AttemptId" : "a.session_id = @SessionId";
        var sql = $"""
            SELECT a.attempt_id AS "AttemptId", a.session_id AS "SessionId", a.student_id AS "StudentId",
                   e.event_id AS "EventId", e.page_instance_id AS "PageInstanceId", e.sequence AS "Sequence",
                   e.occurred_at AS "OccurredAt", e.received_at AS "ReceivedAt",
                   e.question_id AS "QuestionId", e.signal::text AS "Signal"
            FROM monitored_attempts a JOIN monitoring_events e ON a.attempt_id = e.attempt_id
            WHERE {scopeFilter} AND (@Since::timestamptz IS NULL OR e.received_at>@Since) AND (a.finished_at IS NULL OR e.occurred_at <= a.finished_at)
            ORDER BY e.occurred_at, e.page_instance_id, e.sequence, e.event_id
            LIMIT @Limit OFFSET @Offset
            """;

        var query = new CommandDefinition(sql, new {
            SessionId = sessionId,
            AttemptId = attemptId,
            Since = since,
            Limit = limit + 1,
            Offset = offset
        }, transaction, cancellationToken: ct);
        var rows = (await ConnectionOf(transaction).QueryAsync<SignalRow>(query)).AsList();
        return new SignalPage(rows.Take(limit).Select(row => row.ToSignal()).ToArray(),
            rows.Count > limit ? offset + limit : null, since.HasValue);
    }
}