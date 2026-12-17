using System.Text.Json;
using Dapper;
using Microsoft.Extensions.Caching.Memory;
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

internal sealed partial class PostgresRuntime
{
    private enum AttemptAction { Save, Move, Submit }

    public async Task<ErrOr<AttemptView>> Start(Guid session, UserId user, string? key, CancellationToken ct, Delivery delivery = Delivery.Plain) {
        await using var db = await store.Open(ct);
        await using var tx = await db.BeginTransactionAsync(ct);
        var row = await ReadRuntime(db, tx, session, RuntimeLock.Shared, ct);
        if (row is null) return RuntimeErrors.NotFound;

        var participant = await db.QuerySingleOrDefaultAsync<ParticipantRow>(new CommandDefinition("""
            SELECT student_id,eligible,attempts_used,last_run_id FROM participants
            WHERE session_id=@Session AND student_id=@Student FOR UPDATE
            """, new { Session = session, Student = user.Value }, tx, cancellationToken: ct));
        if (participant is null || (!participant.Eligible && participant.AttemptsUsed == 0))
            return RuntimeErrors.NotFound;

        var settings = row.ReadSettings();
        if (settings is null) return RuntimeErrors.NotReady;
        var currentRun = row.ReadRun();
        var managed = settings.Navigation == NavigationMode.SharedAndControlled;
        if (managed && currentRun is not null &&
            !await IsAdmitted(db, tx, session, currentRun.RunId, user.Value, ct))
            return RuntimeErrors.AdmissionRequired;
        if (key is not null) {
            var receipt = await db.QuerySingleOrDefaultAsync<Guid?>(new CommandDefinition("""
                SELECT attempt_id FROM attempt_requests WHERE session_id=@Session AND student_id=@Student AND request_key=@Key
                """, new { Session = session, Student = user.Value, Key = key }, tx, cancellationToken: ct));
            if (receipt is Guid previous) {
                var old = await ReadAttempt(db, tx, previous, user.Value, false, ct);
                return old is null ? RuntimeErrors.Removed : new Ok<AttemptView>(ViewAttempt(old, row, settings, currentRun, time.GetUtcNow(), delivery));
            }
        }

        // Lock order is runtime, participant, attempt. Other student requests may share the same runtime lock.
        var active = await db.QuerySingleOrDefaultAsync<AttemptRow>(new CommandDefinition($"""
            SELECT {AttemptColumns} FROM attempts WHERE session_id=@Session AND student_id=@Student
                AND finished_at IS NULL FOR UPDATE
            """, new { Session = session, Student = user.Value }, tx, cancellationToken: ct));
        if (active is not null) {
            var now = time.GetUtcNow();
            await FinishIfElapsed(db, tx, row, active, now, ct);
            if (key is not null) await SaveAttemptReceipt(db, tx, active, key, ct);
            await tx.CommitAsync(ct);
            return new Ok<AttemptView>(ViewAttempt(active, row, settings, currentRun, now, delivery));
        }
        if (!participant.Eligible) return RuntimeErrors.NotFound;
        var status = row.Status(time.GetUtcNow(), settings, currentRun);
        if (status is RuntimeStatus.Finished or RuntimeStatus.Cancelled or RuntimeStatus.Closing)
            return RuntimeErrors.Closed;
        if (status != RuntimeStatus.Running || row.TestVersionId is not Guid version ||
            (managed && currentRun is not { Position: >= 0 })) return RuntimeErrors.NotReady;
        if (participant.AttemptsUsed >= row.MaxAttempts || (currentRun is not null && participant.LastRunId == currentRun.RunId))
            return RuntimeErrors.NoAttemptRemaining;

        var number = participant.AttemptsUsed + 1;
        VariantSnapshot variant;
        try {
            variant = currentRun?.Variant ?? await TakeVariant(db, tx, version,
                StableRequestId(session, user.Value, number, false), ct);
        }
        catch (Exception ex) when (IsStorageUnavailable(ex, ct)) {
            return RuntimeErrors.VariantsUnavailable;
        }
        var started = time.GetUtcNow();
        if (row.Status(started, settings, currentRun) != RuntimeStatus.Running) return RuntimeErrors.Closed;
        var attempt = new AttemptRow {
            AttemptId = Guid.NewGuid(), SessionId = session, StudentId = user.Value, RunId = currentRun?.RunId,
            AttemptNumber = number, StartedAt = started,
            Deadline = !managed && settings.AttemptDurationSeconds is int seconds ? started.AddSeconds(seconds) : null,
            Position = currentRun?.Position ?? 0, Variant = AppJson.Write(variant),
            PreloadSecret = System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)
        };
        if (!managed) StartQuestionClock(attempt, variant.Questions[0], started);
        await db.ExecuteAsync(new CommandDefinition("""
            UPDATE participants SET attempts_used=@AttemptNumber,last_run_id=coalesce(@RunId,last_run_id)
                WHERE session_id=@SessionId AND student_id=@StudentId;
            INSERT INTO attempts(attempt_id,session_id,student_id,run_id,attempt_number,started_at,deadline,position,variant,question_deadlines,preload_secret)
                VALUES(@AttemptId,@SessionId,@StudentId,@RunId,@AttemptNumber,@StartedAt,@Deadline,@Position,CAST(@Variant AS jsonb),CAST(@QuestionDeadlines AS jsonb),@PreloadSecret)
            """, attempt, tx, cancellationToken: ct));
        if (key is not null) await SaveAttemptReceipt(db, tx, attempt, key, ct);
        await Notify(db, tx, session, true, ct);
        await tx.CommitAsync(ct);
        return new Ok<AttemptView>(ViewAttempt(attempt, row, settings, currentRun, started, delivery));
    }

    public Task<ErrOr<AttemptView>> Get(AttemptId attempt, UserId user, CancellationToken ct) =>
        ReadForStudent(attempt, user, false, ct);

    public Task<ErrOr<AttemptView>> GetReview(AttemptId attempt, UserId user, CancellationToken ct, Delivery delivery = Delivery.Plain) =>
        ReadForStudent(attempt, user, true, ct, delivery);

    private async Task<ErrOr<AttemptView>> ReadForStudent(AttemptId attempt, UserId user, bool review, CancellationToken ct, Delivery delivery = Delivery.Plain) {
        await using var db = await store.Open(ct);
        var stored = await ReadAttempt(db, null, attempt.Value, user.Value, false, ct);
        if (stored is null && review)
            stored = await db.QuerySingleOrDefaultAsync<AttemptRow>(new CommandDefinition($"""
                SELECT {StoredAttemptColumns} FROM attempt_history WHERE attempt_id=@Attempt AND student_id=@User
                """, new { Attempt = attempt.Value, User = user.Value }, cancellationToken: ct));
        if (stored is null) return RuntimeErrors.NotFound;
        var row = await ReadRuntime(db, null, stored.SessionId, RuntimeLock.None, ct);
        var settings = row?.ReadSettings();
        if (row is null || settings is null) return RuntimeErrors.NotReady;
        if (stored.FinishedAt is null && stored.RunId is Guid run &&
            !await IsAdmitted(db, null, row.SessionId, run, user.Value, ct)) return RuntimeErrors.AdmissionRequired;
        return new Ok<AttemptView>(ViewAttempt(stored, row, settings, row.ReadRun(), time.GetUtcNow(), delivery));
    }

    private sealed class WindowRow
    {
        public DateTimeOffset StartedAt { get; set; }
        public DateTimeOffset? FinishedAt { get; set; }
        public Guid[] QuestionIds { get; set; } = [];
    }

    public async Task<MonitoringWindow?> GetMonitoringWindow(AttemptId attempt, UserId user, Guid session, CancellationToken ct, bool includeQuestions = true) {
        await using var db = await store.Open(ct);
        var row = await db.QuerySingleOrDefaultAsync<WindowRow>(new CommandDefinition("""
            SELECT a.started_at, least(a.finished_at,a.deadline,r.finished_at,r.ends_at,r.cancelled_at) AS finished_at,
                   CASE WHEN @IncludeQuestions THEN ARRAY(SELECT (q->>'questionId')::uuid FROM jsonb_array_elements(a.variant->'questions') q) ELSE '{}'::uuid[] END AS question_ids
            FROM attempts a JOIN session_runtime r USING(session_id)
            WHERE a.attempt_id=@Attempt AND a.student_id=@User AND a.session_id=@Session AND r.monitoring_enabled
            """, new { Attempt = attempt.Value, User = user.Value, Session = session, IncludeQuestions = includeQuestions }, cancellationToken: ct));
        return row is null ? null : new MonitoringWindow(row.StartedAt, row.FinishedAt, row.QuestionIds);
    }

    public Task<ErrOr<AttemptView>> Save(AttemptId attempt, Guid question, UserId user, JsonElement answer,
        CancellationToken ct) => Mutate(attempt, user, AttemptAction.Save, question, 0, answer, ct);

    public Task<ErrOr<AttemptView>> Move(AttemptId attempt, UserId user, int position, CancellationToken ct, Delivery delivery = Delivery.Plain) =>
        Mutate(attempt, user, AttemptAction.Move, default, position, default, ct, delivery);

    public Task<ErrOr<AttemptView>> Submit(AttemptId attempt, UserId user, CancellationToken ct) =>
        Mutate(attempt, user, AttemptAction.Submit, default, 0, default, ct);

    private async Task<ErrOr<AttemptView>> Mutate(AttemptId attemptId, UserId user, AttemptAction action,
        Guid questionId, int position, JsonElement answer, CancellationToken ct, Delivery delivery = Delivery.Plain) {
        await using var db = await store.Open(ct);
        await using var tx = await db.BeginTransactionAsync(ct);
        if (!cache.TryGetValue((user.Value, attemptId.Value), out Guid session)) {
            var resolved = await db.QuerySingleOrDefaultAsync<Guid?>(new CommandDefinition(
                "SELECT session_id FROM attempts WHERE attempt_id=@Id AND student_id=@Student",
                new { Id = attemptId.Value, Student = user.Value }, tx, cancellationToken: ct));
            if (resolved is null) return RuntimeErrors.NotFound;
            session = resolved.Value;
        }
        var (row, attempt, run) = await LockMutation(db, tx, session, user.Value, attemptId.Value, ct);
        if (attempt is null) return RuntimeErrors.NotFound;
        if (row?.ReadSettings() is not TestSettings settings) return RuntimeErrors.NotReady;
        var now = time.GetUtcNow();
        await FinishIfElapsed(db, tx, row, attempt, now, ct);
        if (attempt.FinishedAt is not null) {
            await tx.CommitAsync(ct);
            return action == AttemptAction.Submit ? new Ok<AttemptView>(ViewAttempt(attempt, row, settings, run, now, delivery))
                : RuntimeErrors.Closed;
        }

        if (attempt.RunId is not null && !attempt.Admitted)
            return RuntimeErrors.AdmissionRequired;
        var status = row.Status(now, settings, run);
        if (action == AttemptAction.Submit) {
            await FinishAttempt(db, tx, row, attempt, now, SubmissionReason.Manual, ct);
            await Notify(db, tx, row.SessionId, true, ct);
            await tx.CommitAsync(ct);
            return new Ok<AttemptView>(ViewAttempt(attempt, row, settings, run, now, delivery));
        }
        if (status != RuntimeStatus.Running) return RuntimeErrors.NotReady;

        var variant = attempt.ReadVariant();
        if (action == AttemptAction.Move) {
            if (settings.Navigation == NavigationMode.SharedAndControlled || position < 0 ||
                position >= variant.Questions.Length ||
                (settings.Navigation == NavigationMode.OnlyForward && position != attempt.Position && position != attempt.Position + 1))
                return RuntimeErrors.InvalidPosition;
            if (attempt.Position != position)
                await RecordAction(db, tx, attempt.AttemptId, now, position, null, "Navigated", ct);
            attempt.Position = position;
            StartQuestionClock(attempt, variant.Questions[position], now);
            await db.ExecuteAsync(new CommandDefinition("""
                UPDATE attempts SET position=@Position,question_deadlines=CAST(@QuestionDeadlines AS jsonb)
                WHERE attempt_id=@AttemptId
                """, attempt, tx, cancellationToken: ct));
        }
        else {
            var questionPosition = Array.FindIndex(variant.Questions, question => question.QuestionId == questionId);
            var activeRun = run is not null && attempt.RunId == run.RunId ? run : null;
            if (activeRun is { PausedAt: null } && activeRun.QuestionDeadline <= now)
                return RuntimeErrors.QuestionClosed;
            if (questionPosition < 0 || !RuntimeRules.CanAnswer(settings.Navigation, questionPosition,
                    activeRun?.Position ?? attempt.Position, activeRun?.Accepting == true, activeRun?.PausedAt is not null))
                return RuntimeErrors.InvalidPosition;

            if (attempt.RunId is null && variant.Questions[questionPosition].QuestionDurationSeconds is > 0) {
                if (!attempt.ReadDeadlines().TryGetValue(questionId, out var deadline)) return RuntimeErrors.InvalidPosition;
                if (deadline <= now) return RuntimeErrors.QuestionClosed;
            }
            if (!AnswerRules.IsValid(variant.Questions[questionPosition].AnswerPresentation, answer))
                return RuntimeErrors.InvalidAnswer;
            var answers = attempt.ReadAnswers();
            if (answers.TryGetValue(questionId, out var saved) && JsonElement.DeepEquals(saved, answer))
                return new Ok<AttemptView>(ViewAttempt(attempt, row, settings, run, now, delivery));
            if (answers.ContainsKey(questionId) && !settings.AllowAnswerEditing)
                return RuntimeErrors.EditingDisabled;

            answers[questionId] = answer;
            var initial = saved.ValueKind == JsonValueKind.Undefined;
            await db.ExecuteAsync(new CommandDefinition("""
                UPDATE attempts SET answers=jsonb_set(answers, ARRAY[@QuestionId::text], CAST(@Answer AS jsonb))
                WHERE attempt_id=@AttemptId;
                INSERT INTO attempt_actions(attempt_id, occurred_at, position, question_id, kind)
                VALUES(@AttemptId,@Now,@Position,@QuestionId,@Kind);
                SELECT pg_notify('platform_runtime', @Message) WHERE @Notify
                """, new {
                    attempt.AttemptId, Answer = answer.GetRawText(), Now = now, Position = questionPosition, QuestionId = questionId,
                    Kind = initial ? "Answered" : "Edited", Notify = initial && activeRun is not null,
                    Message = row.SessionId + ":teacher"
                }, tx, cancellationToken: ct));
        }
        await tx.CommitAsync(ct);
        return new Ok<AttemptView>(ViewAttempt(attempt, row, settings, run, now, delivery));
    }

    // The attempt row is locked on navigation. Revisiting or retrying never grants more time.
    private static void StartQuestionClock(AttemptRow attempt, VariantQuestion question, DateTimeOffset now) {
        if (question.QuestionDurationSeconds is not > 0) return;
        var deadlines = attempt.ReadDeadlines();
        if (deadlines.TryAdd(question.QuestionId, now.AddSeconds(question.QuestionDurationSeconds.Value)))
            attempt.QuestionDeadlines = AppJson.Write(deadlines);
    }

    private static Task<AttemptRow?> ReadAttempt(NpgsqlConnection db, NpgsqlTransaction? tx, Guid attempt, Guid user,
        bool update, CancellationToken ct) =>
        db.QuerySingleOrDefaultAsync<AttemptRow>(new CommandDefinition($"""
            SELECT {AttemptColumns} FROM attempts WHERE attempt_id=@Attempt AND student_id=@User {(update ? "FOR UPDATE" : "")}
            """, new { Attempt = attempt, User = user }, tx, cancellationToken: ct));

    private static Task SaveAttemptReceipt(NpgsqlConnection db, NpgsqlTransaction tx, AttemptRow row, string key, CancellationToken ct) =>
        db.ExecuteAsync(new CommandDefinition("""
            INSERT INTO attempt_requests(session_id,student_id,request_key,attempt_id)
            VALUES(@SessionId,@StudentId,@Key,@AttemptId) ON CONFLICT DO NOTHING
            """, new { row.SessionId, row.StudentId, Key = key, row.AttemptId }, tx, cancellationToken: ct));

    private AttemptView ViewAttempt(AttemptRow attempt, RuntimeRow row, TestSettings settings, ControlledRun? run,
        DateTimeOffset now, Delivery delivery) {
        var variant = attempt.ReadVariant();
        var answers = attempt.ReadAnswers();
        var managed = settings.Navigation == NavigationMode.SharedAndControlled;
        var activeRun = run is not null && run.RunId == attempt.RunId ? run : null;
        var currentPosition = activeRun?.Position ?? attempt.Position;
        var showReferences = RuntimeRules.ShowReference(settings.EffectiveCorrectAnswersVisibility, now,
            attempt.FinishedAt, row.FinishedAt.HasValue, false);
        var deadlines = attempt.ReadDeadlines();
        DateTimeOffset? questionDeadline = !managed && attempt.FinishedAt is null &&
            deadlines.TryGetValue(variant.Questions[currentPosition].QuestionId, out var until) ? until : null;
        var questions = variant.Questions.Select((question, index) => (question, index)).Where(item => {
            if (!managed) {
                if (attempt.FinishedAt.HasValue || item.index == currentPosition) return true;
                return settings.Navigation == NavigationMode.FreeNavigation &&
                    (item.question.QuestionDurationSeconds is null || deadlines.ContainsKey(item.question.QuestionId));
            }
            if (attempt.FinishedAt.HasValue) return showReferences || answers.ContainsKey(item.question.QuestionId) ||
                activeRun?.Revealed.Contains(item.index) == true;
            return activeRun is not null && item.index == currentPosition;
        }).Select(item => ViewQuestion(item.question, item.index, answers.TryGetValue(item.question.QuestionId, out var answer) ? answer : null,
            showReferences || activeRun?.Revealed.Contains(item.index) == true)).ToArray();
        var cutoff = managed ? activeRun?.PausedAt is null ? activeRun?.QuestionDeadline : null : attempt.Deadline;
        var deadline = Earlier(cutoff, row.EndsAt);
        var canMonitor = row.MonitoringEnabled && attempt.FinishedAt is null && !row.IsTerminal &&
            !(row.EndsAt <= now) &&
            (managed ? activeRun is not null : attempt.Deadline is null || attempt.Deadline > now);
        var view = new AttemptView(attempt.AttemptId, attempt.SessionId, attempt.AttemptNumber, settings.Navigation, currentPosition,
            variant.Questions.Length, questions, attempt.StartedAt, deadline, attempt.FinishedAt,
            settings.AllowAnswerEditing, answers.Count, now, CanMonitor: canMonitor,
            MonitoringEnabled: row.MonitoringEnabled, ObfuscationEnabled: row.ObfuscationEnabled,
            QuestionDeadline: questionDeadline, BlockSuspiciousActions: settings.BlockSuspiciousActions,
            AnsweredPositions: Enumerable.Range(0, variant.Questions.Length)
                .Where(i => answers.ContainsKey(variant.Questions[i].QuestionId)).ToArray());
        return Protect(view, attempt, variant, delivery);
    }

    private static async Task FinishIfElapsed(NpgsqlConnection db, NpgsqlTransaction tx, RuntimeRow row, AttemptRow attempt,
        DateTimeOffset now, CancellationToken ct) {
        if (attempt.FinishedAt.HasValue) return;
        var sessionCutoff = row.FinishedAt ?? row.CancelledAt ?? row.EndsAt;
        var attemptCutoff = attempt.RunId is null ? attempt.Deadline : null;
        if (sessionCutoff <= now && (attemptCutoff is null || sessionCutoff <= attemptCutoff))
            await FinishAttempt(db, tx, row, attempt, sessionCutoff.Value, SubmissionReason.SessionEnded, ct);
        else if (attemptCutoff is DateTimeOffset deadline && deadline <= now)
            await FinishAttempt(db, tx, row, attempt, deadline, SubmissionReason.AttemptTimeout, ct);
        else return;

        await Notify(db, tx, row.SessionId, true, ct);
    }

    private static async Task FinishOpenAttempts(NpgsqlConnection db, NpgsqlTransaction tx, RuntimeRow row,
        Guid? runId, DateTimeOffset cutoff, CancellationToken ct) {
        var active = await db.QueryAsync<AttemptRow>(new CommandDefinition($"""
            SELECT {AttemptColumns} FROM attempts WHERE session_id=@SessionId AND finished_at IS NULL
                AND (CAST(@RunId AS uuid) IS NULL OR run_id=@RunId)
            ORDER BY student_id FOR UPDATE
            """, new { row.SessionId, RunId = runId }, tx, cancellationToken: ct));
        foreach (var attempt in active) {
            var deadline = attempt.RunId is null ? attempt.Deadline : null;
            var timeout = deadline < cutoff;
            await FinishAttempt(db, tx, row, attempt, timeout ? deadline!.Value : cutoff,
                timeout ? SubmissionReason.AttemptTimeout : SubmissionReason.SessionEnded, ct);
        }
    }

    private static async Task FinishAttempt(NpgsqlConnection db, NpgsqlTransaction tx, RuntimeRow row, AttemptRow attempt,
        DateTimeOffset finished, SubmissionReason reason, CancellationToken ct) {
        if (attempt.FinishedAt is not null) return;
        attempt.FinishedAt = finished < attempt.StartedAt ? attempt.StartedAt : finished;
        var variant = attempt.ReadVariant();
        var answers = attempt.ReadAnswers();
        var questions = variant.Questions.Select(question => new SubmittedQuestion(question.QuestionId, question.Content,
            question.MaxScore, question.AnswerPresentation, answers.TryGetValue(question.QuestionId, out var answer) ? answer : null,
            question.GradingRule, question.ExpectedAnswer, question.Explanation, question.ContentItems)).ToArray();

        await db.ExecuteAsync(new CommandDefinition("""
            UPDATE attempts SET finished_at=@FinishedAt,reason=@Reason WHERE attempt_id=@AttemptId;
            UPDATE participants SET submitted_attempts=submitted_attempts+1 WHERE session_id=@SessionId AND student_id=@StudentId
            """, new { attempt.FinishedAt, Reason = reason.ToString(), attempt.AttemptId, attempt.SessionId, attempt.StudentId },
            tx, cancellationToken: ct));
        await Outbox.Add(db, tx, TopicNames.AttemptFinished, attempt.AttemptId, new AttemptFinished(attempt.AttemptId,
            attempt.SessionId, variant.TestId, attempt.StudentId, row.SupervisorId!.Value, attempt.AttemptNumber,
            attempt.StartedAt, attempt.FinishedAt.Value, reason, questions), ct);
    }

    internal static DateTimeOffset? Earlier(DateTimeOffset? first, DateTimeOffset? second) =>
        first is null || second < first ? second : first;

    public static Task MarkSent(NpgsqlConnection db, NpgsqlTransaction tx, Guid id, CancellationToken ct) =>
        db.ExecuteAsync(new CommandDefinition("UPDATE attempts SET sent=true WHERE attempt_id=@Id AND finished_at IS NOT NULL",
            new { Id = id }, tx, cancellationToken: ct));
}