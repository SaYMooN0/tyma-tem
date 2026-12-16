using Dapper;
using Npgsql;
using Shared.Domain.Errors;
using Shared.Domain.Ids;
using Shared.Domain.Serialization;
using Shared.Domain.Tests.Rules;
using Shared.Domain.Users;
using Shared.IntegrationEvents;

namespace ResultsService.Database;

internal sealed class ResultsProjection : IResultsProjection
{
    public Task<ErrOrNothing> Apply(
        IntegrationEvent evt, NpgsqlConnection db, NpgsqlTransaction tx, CancellationToken ct) =>
        evt switch {
            NewUserAdded student => ApplyStudent(db, tx, student, ct),
            SessionPreparationRequested preparation => ApplyVisibility(db, tx, preparation, ct),
            SessionParticipantsListChanged roster => ApplyRoster(db, tx, roster, ct),
            SessionTimeChanged schedule => ApplySchedule(db, tx, schedule, ct),
            SessionCancelled cancellation => ApplyCancellation(db, tx, cancellation, ct),
            SessionFinished closure => ApplyClosure(db, tx, closure, ct),
            AttemptFinished submission => ApplySubmission(db, tx, submission, ct),
            AttemptGraded grade => ApplyGrade(db, tx, grade, ct),
            _ => Task.FromResult<ErrOrNothing>(new Ok())
        };

    private static async Task<ErrOrNothing> ApplyStudent(
        NpgsqlConnection db, NpgsqlTransaction tx, NewUserAdded evt, CancellationToken ct) {
        if (evt.Role != UserRole.Student)
            return new Ok();
        if (evt.UserId == Guid.Empty || !GroupId.TryCreate(evt.GroupId, out var group))
            return Invalid("A student event requires a valid ID and group.");

        await db.ExecuteAsync(new CommandDefinition("""
            INSERT INTO result_students (student_id, group_id) VALUES (@UserId, @GroupId)
            ON CONFLICT (student_id) DO NOTHING
            """, new { evt.UserId, GroupId = group.Value }, tx, cancellationToken: ct));
        return new Ok();
    }

    private static async Task<ErrOrNothing> ApplyVisibility(
        NpgsqlConnection db, NpgsqlTransaction tx, SessionPreparationRequested evt, CancellationToken ct) {
        if (evt.SessionId == Guid.Empty || evt.SupervisorId == Guid.Empty || evt.SessionRevision < 0)
            return Invalid("The session and supervisor IDs and revision must be valid.");

        await db.ExecuteAsync(new CommandDefinition("""
            INSERT INTO result_sessions (session_id, supervisor_id, session_name, test_version_id, visibility, visibility_revision)
            VALUES (@SessionId, @SupervisorId, @SessionName, @TestVersionId, CAST(@Visibility AS jsonb), @SessionRevision)
            ON CONFLICT (session_id) DO UPDATE SET supervisor_id = COALESCE(result_sessions.supervisor_id, excluded.supervisor_id),
                session_name = COALESCE(result_sessions.session_name, excluded.session_name),
                test_version_id = COALESCE(result_sessions.test_version_id, excluded.test_version_id),
                visibility = excluded.visibility, visibility_revision = excluded.visibility_revision
            WHERE result_sessions.visibility_revision < excluded.visibility_revision
                AND (result_sessions.supervisor_id IS NULL OR result_sessions.supervisor_id = excluded.supervisor_id)
                AND (result_sessions.test_version_id IS NULL OR result_sessions.test_version_id = excluded.test_version_id)
            """, new {
            evt.SessionId,
            evt.SupervisorId,
            evt.SessionName,
            TestVersionId = evt.TestId.Value,
            evt.SessionRevision,
            Visibility = AppJson.Write(evt.ResultVisibility)
        }, tx, cancellationToken: ct));

        return await ApplySchedule(db, tx, new SessionTimeChanged(
            evt.SessionId, evt.SessionRevision, evt.StartsAt, evt.EndsAt), ct);
    }

    private static async Task<ErrOrNothing> ApplyRoster(
        NpgsqlConnection db, NpgsqlTransaction tx, SessionParticipantsListChanged evt, CancellationToken ct) {
        if (evt.SessionId == Guid.Empty || evt.SupervisorId == Guid.Empty || evt.SessionRevision < 0)
            return Invalid("The session and supervisor IDs and revision must be valid.");
        var ids = evt.ParticipantIds.Distinct().Order().ToArray();
        if (ids.Contains(Guid.Empty))
            return Invalid("A participant ID must be nonempty.");

        await db.ExecuteAsync(new CommandDefinition("""
            INSERT INTO result_sessions (session_id, supervisor_id, session_name, test_version_id, test_name,
                roster_revision, participant_ids)
            VALUES (@SessionId, @SupervisorId, @SessionName, @TestVersionId, @TestName, @SessionRevision, @ParticipantIds)
            ON CONFLICT (session_id) DO UPDATE SET supervisor_id = excluded.supervisor_id,
                session_name = excluded.session_name, test_version_id = excluded.test_version_id,
                test_name = COALESCE(excluded.test_name, result_sessions.test_name),
                roster_revision = excluded.roster_revision, participant_ids = excluded.participant_ids
            WHERE result_sessions.roster_revision < excluded.roster_revision
                AND (result_sessions.supervisor_id IS NULL OR result_sessions.supervisor_id = excluded.supervisor_id)
                AND (result_sessions.test_version_id IS NULL OR result_sessions.test_version_id = excluded.test_version_id)
            """, new {
            evt.SessionId,
            evt.SupervisorId,
            evt.SessionName,
            TestVersionId = evt.TestId.Value,
            evt.TestName,
            evt.SessionRevision,
            ParticipantIds = ids
        }, tx, cancellationToken: ct));
        return new Ok();
    }

    private static async Task<ErrOrNothing> ApplySchedule(
        NpgsqlConnection db, NpgsqlTransaction tx, SessionTimeChanged evt, CancellationToken ct) {
        if (evt.SessionId == Guid.Empty || evt.SessionRevision < 0)
            return Invalid("The session ID and revision must be valid.");

        await db.ExecuteAsync(new CommandDefinition("""
            INSERT INTO result_sessions (session_id, schedule_revision, starts_at, ends_at)
            VALUES (@SessionId, @SessionRevision, @StartsAt, @EndsAt)
            ON CONFLICT (session_id) DO UPDATE SET schedule_revision = excluded.schedule_revision,
                starts_at = excluded.starts_at, ends_at = excluded.ends_at
            WHERE result_sessions.schedule_revision < excluded.schedule_revision
            """, new {
            evt.SessionId,
            evt.SessionRevision,
            StartsAt = evt.StartsAt?.UtcDateTime,
            EndsAt = evt.EndsAt?.UtcDateTime
        }, tx, cancellationToken: ct));
        return new Ok();
    }

    private static async Task<ErrOrNothing> ApplyCancellation(
        NpgsqlConnection db, NpgsqlTransaction tx, SessionCancelled evt, CancellationToken ct) {
        if (evt.SessionId == Guid.Empty || evt.SessionRevision < 0)
            return Invalid("The session ID and revision must be valid.");

        await db.ExecuteAsync(new CommandDefinition("""
            INSERT INTO result_sessions (session_id, cancellation_revision, cancelled_at)
            VALUES (@SessionId, @SessionRevision, @CancelledAt)
            ON CONFLICT (session_id) DO UPDATE SET cancellation_revision = excluded.cancellation_revision,
                cancelled_at = excluded.cancelled_at
            WHERE result_sessions.cancellation_revision < excluded.cancellation_revision
            """, new { evt.SessionId, evt.SessionRevision, CancelledAt = evt.CancelledAt.UtcDateTime },
            tx, cancellationToken: ct));
        return new Ok();
    }

    private static async Task<ErrOrNothing> ApplySubmission(
        NpgsqlConnection db, NpgsqlTransaction tx, AttemptFinished evt, CancellationToken ct) {
        if (evt.SessionId == Guid.Empty || evt.StudentId == Guid.Empty || evt.AttemptId == Guid.Empty ||
            evt.SupervisorId == Guid.Empty || evt.AttemptNumber < 1 ||
            evt.Questions.DistinctBy(question => question.QuestionId).Count() != evt.Questions.Length)
            return Invalid("The submission IDs and attempt number must be valid.");

        await db.ExecuteAsync(new CommandDefinition("""
            INSERT INTO result_sessions (session_id, test_version_id, supervisor_id)
            VALUES (@SessionId, @TestVersionId, @SupervisorId)
            ON CONFLICT (session_id) DO UPDATE SET
                test_version_id = COALESCE(result_sessions.test_version_id, excluded.test_version_id),
                supervisor_id = COALESCE(result_sessions.supervisor_id, excluded.supervisor_id)
            WHERE result_sessions.test_version_id IS NULL OR result_sessions.supervisor_id IS NULL;
            INSERT INTO result_attempts (attempt_id, session_id, student_id, attempt_number, finished_at, question_scores)
            VALUES (@AttemptId, @SessionId, @StudentId, @AttemptNumber, @FinishedAt, CAST(@Pending AS jsonb))
            ON CONFLICT (attempt_id) DO UPDATE SET attempt_number = excluded.attempt_number, finished_at = excluded.finished_at
            WHERE result_attempts.session_id = excluded.session_id AND result_attempts.student_id = excluded.student_id
                AND result_attempts.finished_at IS NULL
            """, new {
            evt.AttemptId,
            evt.SessionId,
            evt.StudentId,
            TestVersionId = evt.TestId.Value,
            evt.SupervisorId,
            evt.AttemptNumber,
            // A grade arriving before its submission already contains the authoritative scores.
            Pending = AppJson.Write(evt.Questions.Where(QuestionScoring.IsManualSubmission)
                .ToDictionary(question => question.QuestionId, _ => (decimal?)null)),
            FinishedAt = evt.FinishedAt.UtcDateTime
        }, tx, cancellationToken: ct));
        return new Ok();
    }

    private static async Task<ErrOrNothing> ApplyGrade(
        NpgsqlConnection db, NpgsqlTransaction tx, AttemptGraded evt, CancellationToken ct) {
        if (evt.SessionId == Guid.Empty || evt.StudentId == Guid.Empty || evt.AttemptId == Guid.Empty ||
            evt.GradeVersion < 1 || evt.Score < 0 || evt.Score > evt.MaxScore ||
            evt.QuestionScores?.Any(pair => pair.Key == Guid.Empty || pair.Value < 0 || pair.Value > evt.MaxScore) == true)
            return Invalid("Invalid published grade.");

        await db.ExecuteAsync(new CommandDefinition("""
            INSERT INTO result_sessions (session_id) VALUES (@SessionId) ON CONFLICT DO NOTHING;
            INSERT INTO result_attempts (attempt_id, session_id, student_id, grade_version, score, max_score, graded_at, question_scores)
            VALUES (@AttemptId, @SessionId, @StudentId, @GradeVersion, @Score, @MaxScore, @GradedAt, CAST(@Scores AS jsonb))
            ON CONFLICT (attempt_id) DO UPDATE SET grade_version = excluded.grade_version,
                score = excluded.score, max_score = excluded.max_score, graded_at = excluded.graded_at,
                question_scores = excluded.question_scores
            WHERE result_attempts.session_id = excluded.session_id AND result_attempts.student_id = excluded.student_id
                AND (result_attempts.grade_version IS NULL OR result_attempts.grade_version < excluded.grade_version)
            """, new {
            evt.AttemptId,
            evt.SessionId,
            evt.StudentId,
            evt.GradeVersion,
            Scores = evt.QuestionScores is null ? null : AppJson.Write(evt.QuestionScores),
            evt.Score,
            evt.MaxScore,
            GradedAt = evt.GradedAt.UtcDateTime
        }, tx, cancellationToken: ct));
        return new Ok();
    }

    private static async Task<ErrOrNothing> ApplyClosure(
        NpgsqlConnection db, NpgsqlTransaction tx, SessionFinished evt, CancellationToken ct) {
        if (evt.SessionId == Guid.Empty || evt.SubmittedAttemptCount < 0)
            return Invalid("The session ID and final submission count must be valid.");

        await db.ExecuteAsync(new CommandDefinition("""
            INSERT INTO result_sessions (session_id, finished_at, expected_submissions)
            VALUES (@SessionId, @FinishedAt, @SubmittedAttemptCount)
            ON CONFLICT (session_id) DO UPDATE SET finished_at = excluded.finished_at,
                expected_submissions = excluded.expected_submissions
            WHERE result_sessions.finished_at IS NULL
            """, new { evt.SessionId, FinishedAt = evt.FinishedAt.UtcDateTime, evt.SubmittedAttemptCount },
            tx, cancellationToken: ct));
        return new Ok();
    }

    private static Err Invalid(string message) => new(ErrKind.Validation, "invalid_results_projection_event", message);
}