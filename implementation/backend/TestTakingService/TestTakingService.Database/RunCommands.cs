using Dapper;
using Npgsql;
using Shared.Domain.Errors;
using Shared.Domain.Ids;
using Shared.Domain.Serialization;
using Shared.Domain.Tests;
using Shared.Domain.Users;
using Shared.IntegrationEvents;
using TestTakingService.Core;

namespace TestTakingService.Database;

internal sealed partial class PostgresRuntime
{
    public async Task<ErrOr<RuntimeView>> ChangeRun(Guid session, UserId teacher, RunInstruction instruction,
        CancellationToken ct) {
        await using var db = await store.Open(ct);
        await using var tx = await db.BeginTransactionAsync(ct);
        var row = await ReadRuntime(db, tx, session, RuntimeLock.Exclusive, ct);
        if (row is null || row.SupervisorId != teacher.Value) return RuntimeErrors.NotFound;

        var settings = row.ReadSettings();
        if (settings?.Navigation != NavigationMode.SharedAndControlled || row.TestVersionId is not Guid version)
            return RuntimeErrors.InvalidState;
        var run = row.ReadRun();
        var now = time.GetUtcNow();
        var status = row.Status(now, settings, run);

        if (instruction.Action == RunAction.Finish && run is null && instruction.RunId is not null) {
            // A retry after this run was closed has no further effect.
            var finished = await db.ExecuteScalarAsync<bool>(new CommandDefinition("""
                SELECT EXISTS(SELECT 1 FROM runs WHERE session_id=@Session AND run_id=@RunId AND finished_at IS NOT NULL)
                """, new { Session = session, instruction.RunId }, tx, cancellationToken: ct));
            if (finished) return await ReadView(db, tx, row, teacher.Value, true, now, ct);
        }

        if (instruction.Action == RunAction.Start && instruction.RequestKey is not null) {
            var requested = await db.ExecuteScalarAsync<bool>(new CommandDefinition("""
                SELECT EXISTS(SELECT 1 FROM run_requests WHERE session_id=@Session AND request_key=@RequestKey)
                """, new { Session = session, instruction.RequestKey }, tx, cancellationToken: ct));
            if (requested) return await ReadView(db, tx, row, teacher.Value, true, now, ct);
        }
        if (status is RuntimeStatus.Finished or RuntimeStatus.Cancelled or RuntimeStatus.Closing)
            return RuntimeErrors.Closed;
        if (status is RuntimeStatus.Scheduled or RuntimeStatus.Preparing) return RuntimeErrors.NotReady;

        if (instruction.Action == RunAction.Start) {
            if (run is null) {
                VariantSnapshot selected;
                var number = row.RunNumber + 1;
                try {
                    selected = await TakeVariant(db, tx, version,
                        StableRequestId(session, teacher.Value, number, true), ct, 1);
                }
                catch (Exception ex) when (IsStorageUnavailable(ex, ct)) {
                    return RuntimeErrors.VariantsUnavailable;
                }
                now = time.GetUtcNow();
                if (row.EndsAt <= now) return RuntimeErrors.Closed;
                run = new ControlledRun(Guid.NewGuid(), -1, false, null, [], selected);
                if (await RegisterRun(db, tx, session, run.RunId, now, ct) is Err registrationError)
                    return registrationError;
                row.RunNumber = number;
                row.ActiveRun = AppJson.Write(run);
                await WriteRuntime(db, tx, row, ct);
            }
            if (instruction.RequestKey is not null)
                await db.ExecuteAsync(new CommandDefinition("""
                    INSERT INTO run_requests(session_id,request_key,run_id) VALUES(@Session,@RequestKey,@RunId)
                    """, new { Session = session, instruction.RequestKey, run.RunId }, tx, cancellationToken: ct));
        }
        else {
            if (run is null) return RuntimeErrors.InvalidState;
            var outcome = await UpdateRun(db, tx, row, run, instruction, now, ct);
            if (outcome is Err error) return error;
            if (outcome is Ok<ControlledRun?> update && !ReferenceEquals(run, update.Value)) {
                row.ActiveRun = update.Value is null ? null : AppJson.Write(update.Value);
                await WriteRuntime(db, tx, row, ct);
            }
        }

        var view = await ReadView(db, tx, row, teacher.Value, true, now, ct);
        await tx.CommitAsync(ct);
        return view;
    }

    private static async Task<ErrOr<ControlledRun?>> UpdateRun(NpgsqlConnection db, NpgsqlTransaction tx,
        RuntimeRow row, ControlledRun run, RunInstruction instruction, DateTimeOffset now, CancellationToken ct) {
        switch (instruction.Action) {
            case RunAction.Finish:
                if (run.RunId != instruction.RunId) return RuntimeErrors.InvalidState;
                await FinishOpenAttempts(db, tx, row, run.RunId, now, ct);
                await CloseActiveRun(db, tx, row, now, ct);
                return new Ok<ControlledRun?>(null);
            case RunAction.Question:
                if (instruction.Position == run.Position && run.Position >= 0) return new Ok<ControlledRun?>(run);
                if (run.PausedAt is not null || instruction.Position is not int position ||
                    position != run.Position + 1 || position >= run.Variant.Questions.Length)
                    return RuntimeErrors.InvalidPosition;
                await db.ExecuteAsync(new CommandDefinition("""
                    INSERT INTO run_transitions(run_id,position,occurred_at,question_id)
                    VALUES(@RunId,@Position,@Now,@QuestionId)
                    """, new { run.RunId, Position = position, Now = now, run.Variant.Questions[position].QuestionId },
                    tx, cancellationToken: ct));
                var seconds = run.Variant.Questions[position].QuestionDurationSeconds;
                return new Ok<ControlledRun?>(run with {
                    Position = position,
                    Accepting = true,
                    QuestionDeadline = seconds is > 0 ? now.AddSeconds(seconds.Value) : null
                });
            case RunAction.AcceptAnswers:
                if (run.Position < 0 || run.PausedAt is not null || instruction.Accepting is not bool accepting ||
                    (accepting && run.Revealed.Contains(run.Position))) return RuntimeErrors.InvalidState;
                if (accepting && run.QuestionDeadline <= now) return RuntimeErrors.QuestionClosed;
                return new Ok<ControlledRun?>(accepting == run.Accepting ? run : run with { Accepting = accepting });
            case RunAction.Reveal:
                if (run.Position < 0 || run.PausedAt is not null) return RuntimeErrors.InvalidState;
                return new Ok<ControlledRun?>(run.Revealed.Contains(run.Position) ? run :
                    run with { Revealed = [.. run.Revealed, run.Position], Accepting = false });
            case RunAction.Pause:
                if (run.PausedAt.HasValue) return new Ok<ControlledRun?>(run);
                if (run.Position < 0 || run.Revealed.Contains(run.Position)) return RuntimeErrors.InvalidState;
                if (run.QuestionDeadline <= now) return RuntimeErrors.QuestionClosed;
                return new Ok<ControlledRun?>(run with { PausedAt = now });
            case RunAction.Resume:
                if (run.PausedAt is not DateTimeOffset paused) return new Ok<ControlledRun?>(run);
                return new Ok<ControlledRun?>(run with { PausedAt = null, QuestionDeadline = run.QuestionDeadline + (now - paused) });
            default:
                return RuntimeErrors.InvalidState;
        }
    }

    private static Task CloseActiveRun(NpgsqlConnection db, NpgsqlTransaction tx, RuntimeRow row,
        DateTimeOffset at, CancellationToken ct) => db.ExecuteAsync(new CommandDefinition("""
        UPDATE runs SET finished_at=@At WHERE session_id=@SessionId AND finished_at IS NULL
        """, new { row.SessionId, At = at }, tx, cancellationToken: ct));
}