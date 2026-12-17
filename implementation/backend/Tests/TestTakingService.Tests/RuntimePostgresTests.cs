using System.Net.Http.Json;
using System.Net;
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
using TestTakingService.Database;

namespace Platform.Tests;

public sealed partial class RuntimePostgresTests
{
    [Test]
    public async Task ParallelStartsShareOneAttemptAndEmptyPoolPersistsTwoSpares() {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("PLATFORM_TEST_POSTGRES")))
            Skip.Test("Set PLATFORM_TEST_POSTGRES to run with PostgreSQL.");
        await using var scenario = await Scenario.Create();
        var student = UserId.Create(scenario.Students[0]);
        var views = await Task.WhenAll(scenario.Runtime.Start(scenario.Session, student, "first-tab", default),
            scenario.Runtime.Start(scenario.Session, student, "second-tab", default));
        foreach (var view in views) _ = Value(view);
        await Assert.That(Value(views[1]).AttemptId).IsEqualTo(Value(views[0]).AttemptId);
        await Assert.That(await scenario.FreeVariants()).IsEqualTo(2);
        await Assert.That(scenario.Generator.RequestCounts.SequenceEqual(new[] { 3 })).IsTrue();

        var started = await Task.WhenAll(scenario.Runtime.Start(scenario.Session, UserId.Create(scenario.Students[1]), null, default),
            scenario.Runtime.Start(scenario.Session, UserId.Create(scenario.Students[2]), null, default));
        foreach (var view in started) _ = Value(view);
        await Assert.That(await scenario.FreeVariants()).IsEqualTo(0);

        await using var db = await scenario.Db.Open(default);
        var distinct = await db.ExecuteScalarAsync<int>("SELECT count(DISTINCT variant->>'variantId')::int FROM attempts");
        await Assert.That(distinct).IsEqualTo(3);
    }

    [Test]
    public async Task UnlimitedSoloAttemptCanStillBeSubmittedAfterTheDefaultTimeout(CancellationToken ct) {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("PLATFORM_TEST_POSTGRES")))
            Skip.Test("Set PLATFORM_TEST_POSTGRES to run with PostgreSQL.");
        await using var scenario = await Scenario.Create(attemptSeconds: null);
        var user = UserId.Create(scenario.Students[0]);
        var view = Value(await scenario.Runtime.Start(scenario.Session, user, null, ct));
        await Assert.That(view.Deadline).IsNull();
        await Assert.That(view.CanMonitor).IsTrue();
        scenario.Clock.Advance(TimeSpan.FromHours(2));
        var submitted = Value(await scenario.Runtime.Submit(AttemptId.Create(view.AttemptId), user, ct));
        await Assert.That(submitted.FinishedAt).IsEqualTo(scenario.Clock.GetUtcNow());
    }

    [Test]
    [Arguments(NavigationMode.FreeNavigation)]
    [Arguments(NavigationMode.OnlyForward)]
    public async Task SoloDeadlineStartsOnceAndOnlyClosesTheCurrentQuestion(NavigationMode navigation, CancellationToken ct) {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("PLATFORM_TEST_POSTGRES")))
            Skip.Test("Set PLATFORM_TEST_POSTGRES to run with PostgreSQL.");
        await using var scenario = await Scenario.Create(navigation: navigation, timedPair: true);
        var user = UserId.Create(scenario.Students[0]);
        var view = Value(await scenario.Runtime.Start(scenario.Session, user, null, ct));
        var attempt = AttemptId.Create(view.AttemptId);
        var answer = JsonSerializer.SerializeToElement(scenario.GoodAnswer);
        await Assert.That(view.Questions.Length).IsEqualTo(1);
        await Assert.That(view.QuestionDeadline).IsEqualTo(view.ServerTime.AddSeconds(5));
        scenario.Clock.Advance(TimeSpan.FromSeconds(4));
        var second = Value(await scenario.Runtime.Move(attempt, user, 1, ct));
        await Assert.That(second.QuestionDeadline).IsEqualTo(second.ServerTime.AddSeconds(8));
        scenario.Clock.Advance(TimeSpan.FromSeconds(1));
        if (navigation == NavigationMode.FreeNavigation) {
            var back = Value(await scenario.Runtime.Move(attempt, user, 0, ct));
            await Assert.That(back.QuestionDeadline).IsEqualTo(view.QuestionDeadline);
            await Assert.That(Failure(await scenario.Runtime.Save(attempt, scenario.Question, user, answer, ct)))
                .IsEqualTo(RuntimeErrors.QuestionClosed);
        }
        var retry = Value(await scenario.Runtime.Move(attempt, user, 1, ct));
        await Assert.That(retry.QuestionDeadline).IsEqualTo(second.QuestionDeadline);
        var question = retry.Questions.Single(q => q.Position == 1).QuestionId;
        _ = Value(await scenario.Runtime.Save(attempt, question, user, answer, ct));
        scenario.Clock.Advance(TimeSpan.FromSeconds(7));
        await Assert.That(Failure(await scenario.Runtime.Save(attempt, question, user, answer, ct)))
            .IsEqualTo(RuntimeErrors.QuestionClosed);
        var submitted = Value(await scenario.Runtime.Submit(attempt, user, ct));
        await Assert.That(submitted.AnsweredCount).IsEqualTo(1);
    }

    [Test]
    public async Task MonitoringWindowRequiresStudentSessionAndActualAttempt(CancellationToken ct) {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("PLATFORM_TEST_POSTGRES")))
            Skip.Test("Set PLATFORM_TEST_POSTGRES to run with PostgreSQL.");
        await using var scenario = await Scenario.Create();
        var user = UserId.Create(scenario.Students[0]);
        var view = Value(await scenario.Runtime.Start(scenario.Session, user, null, ct));
        var attempt = AttemptId.Create(view.AttemptId);
        await Assert.That(view.ServerTime).IsEqualTo(scenario.Clock.GetUtcNow());
        var runtime = Value(await scenario.Runtime.GetRuntime(scenario.Session, user, false, ct));
        await Assert.That(runtime.ServerTime).IsEqualTo(scenario.Clock.GetUtcNow());
        await Assert.That(runtime.AttemptDurationSeconds).IsEqualTo(60);
        var active = await scenario.Runtime.GetMonitoringWindow(attempt, user, scenario.Session, ct);
        await Assert.That(active!.QuestionIds.Single()).IsEqualTo(scenario.Question);
        await Assert.That(active.StartedAt).IsEqualTo(view.StartedAt);
        await Assert.That(active.FinishedAt).IsEqualTo(view.Deadline);
        await Assert.That(await scenario.Runtime.GetMonitoringWindow(attempt, user, Guid.NewGuid(), ct)).IsNull();
        var other = UserId.Create(scenario.Students[1]);
        await Assert.That(await scenario.Runtime.GetMonitoringWindow(attempt, other, scenario.Session, ct)).IsNull();
        scenario.Clock.Advance(TimeSpan.FromSeconds(5));
        _ = Value(await scenario.Runtime.Submit(attempt, user, ct));
        var completed = await scenario.Runtime.GetMonitoringWindow(attempt, user, scenario.Session, ct);
        await Assert.That(completed!.FinishedAt).IsEqualTo(scenario.Clock.GetUtcNow());
    }

    [Test]
    public async Task RepeatedPreparationKeepsUnlimitedAttemptsAndDisablesMonitoring(CancellationToken ct) {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("PLATFORM_TEST_POSTGRES")))
            Skip.Test("Set PLATFORM_TEST_POSTGRES to run with PostgreSQL.");
        await using var scenario = await Scenario.Create();
        var student = UserId.Create(scenario.Students[0]);
        var preparation = new SessionPreparationRequested(scenario.Session, 2, TestId.Create(scenario.Version),
            scenario.Teacher, "Test run", [], scenario.Students, null, null, null, new(ResultVisibilityMode.Visible),
            MonitoringEnabled: false, ObfuscationEnabled: true, BlockSuspiciousActions: true);
        await scenario.Deliver((db, tx) => scenario.Runtime.Apply(preparation, db, tx, ct));
        await scenario.Deliver((db, tx) => scenario.Runtime.Apply(preparation, db, tx, ct));
        var stale = preparation with { SessionRevision = 1, MaxAttempts = 1, MonitoringEnabled = true };
        await scenario.Deliver((db, tx) => scenario.Runtime.Apply(stale, db, tx, ct));

        for (var number = 1; number <= 3; number++) {
            var runtime = Value(await scenario.Runtime.GetRuntime(scenario.Session, student, false, ct));
            await Assert.That(runtime.RemainingAttempts).IsNull();
            var view = Value(await scenario.Runtime.Start(scenario.Session, student, null, ct));
            var id = AttemptId.Create(view.AttemptId);
            await Assert.That(view.AttemptNumber).IsEqualTo(number);
            await Assert.That(view.MonitoringEnabled).IsFalse();
            await Assert.That(view.CanMonitor).IsFalse();
            await Assert.That(view.ObfuscationEnabled).IsTrue();
            await Assert.That(view.BlockSuspiciousActions).IsTrue();
            await Assert.That(await scenario.Runtime.GetMonitoringWindow(id, student, scenario.Session, ct)).IsNull();
            _ = Value(await scenario.Runtime.Submit(id, student, ct));
            var review = Value(await scenario.Runtime.GetReview(id, student, ct));
            await Assert.That(review.MonitoringEnabled).IsFalse();
            await Assert.That(await scenario.Runtime.GetMonitoringWindow(id, student, scenario.Session, ct)).IsNull();
        }
    }

    [Test]
    public async Task ObfuscatedRunOnlyExposesTheCurrentQuestionToTheTeacher(CancellationToken ct) {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("PLATFORM_TEST_POSTGRES")))
            Skip.Test("Set PLATFORM_TEST_POSTGRES to run with PostgreSQL.");
        await using var scenario = await Scenario.Create(navigation: NavigationMode.SharedAndControlled);
        var teacher = UserId.Create(scenario.Teacher);
        var student = UserId.Create(scenario.Students[0]);
        var preparation = new SessionPreparationRequested(scenario.Session, 2, TestId.Create(scenario.Version),
            scenario.Teacher, "Test run", [], scenario.Students, null, null, 2, new(ResultVisibilityMode.Visible),
            ObfuscationEnabled: true);
        await scenario.Deliver((db, tx) => scenario.Runtime.Apply(preparation, db, tx, ct));

        var ready = Value(await scenario.Runtime.ChangeRun(scenario.Session, teacher, new(RunAction.Start), ct));
        _ = Value(await scenario.Runtime.Admit(student, ready.Run!.JoinCode, scenario.Session, ct));
        var opened = Value(await scenario.Runtime.ChangeRun(scenario.Session, teacher,
            new(RunAction.Question, Position: 0), ct));
        await Assert.That(opened.Run!.Question!.QuestionId).IsEqualTo(scenario.Question);
        var state = Value(await scenario.Runtime.GetRuntime(scenario.Session, student, false, ct));
        await Assert.That(state.Run!.Question).IsNull();
        await Assert.That(state.Run.AcceptingAnswers).IsTrue();
        var view = Value(await scenario.Runtime.Start(scenario.Session, student, null, ct));
        await Assert.That(view.ObfuscationEnabled).IsTrue();
        await Assert.That(view.CanMonitor).IsTrue();
        await Assert.That(view.Questions.Single().QuestionId).IsEqualTo(scenario.Question);
    }

    [Test]
    public async Task SessionClosureIsIdempotentAndDoesNotAllowEditingAfterSubmission() {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("PLATFORM_TEST_POSTGRES")))
            Skip.Test("Set PLATFORM_TEST_POSTGRES to run with PostgreSQL.");
        await using var scenario = await Scenario.Create(CorrectAnswersVisibilityMode.AfterSession);
        var student = UserId.Create(scenario.Students[0]);
        var started = Value(await scenario.Runtime.Start(scenario.Session, student, "try-1", default));
        await Assert.That((started.Questions).Single().ExpectedAnswer).IsNull();
        await Assert.That(started.Questions).IsNotEmpty();
        var attempt = AttemptId.Create(started.AttemptId);
        var accepted = await scenario.Runtime.Save(attempt, scenario.Question, student,
            JsonSerializer.SerializeToElement(scenario.GoodAnswer), default);
        _ = Value(accepted);

        scenario.Clock.Advance(TimeSpan.FromSeconds(10));
        var request = new SessionFinishRequested(scenario.Session, 1, scenario.Clock.GetUtcNow(), SessionFinishReason.Manual);
        await scenario.Deliver((db, tx) => scenario.Runtime.Apply(request, db, tx, default));
        await scenario.Deliver((db, tx) => scenario.Runtime.Apply(request, db, tx, default));
        var updated = await scenario.Runtime.Save(attempt, scenario.Question, student,
            JsonSerializer.SerializeToElement(Guid.NewGuid()), default);
        await Assert.That(Failure(updated)).IsEqualTo(RuntimeErrors.Closed);

        var resumed = await scenario.Runtime.Get(attempt, student, default);
        var question = Value(resumed).Questions.Single();
        await Assert.That(question.Answer!.Value.GetGuid()).IsEqualTo(scenario.GoodAnswer);
        await Assert.That(question.ExpectedAnswer!.Value.GetGuid()).IsEqualTo(scenario.GoodAnswer);
        await using var db = await scenario.Db.Open(default);
        var events = (await db.QueryAsync<string>("SELECT payload::text FROM outbox WHERE event_type IN ('AttemptFinished','SessionFinished') ORDER BY sequence")).AsList();
        await Assert.That(events.Count).IsEqualTo(2);
        await Assert.That((await Assert.That(EventEnvelope.Parse(events[0]).Body).IsTypeOf<AttemptFinished>())!.AttemptId).IsEqualTo(started.AttemptId);
        await Assert.That((await Assert.That(EventEnvelope.Parse(events[1]).Body).IsTypeOf<SessionFinished>())!.SubmittedAttemptCount).IsEqualTo(1);
    }

    [Test]
    public async Task DeadlineClosesBeforeAnAnswerCanBeCommitted() {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("PLATFORM_TEST_POSTGRES")))
            Skip.Test("Set PLATFORM_TEST_POSTGRES to run with PostgreSQL.");
        await using var scenario = await Scenario.Create();
        var student = UserId.Create(scenario.Students[0]);
        var started = Value(await scenario.Runtime.Start(scenario.Session, student, null, default));
        scenario.Clock.Advance(TimeSpan.FromSeconds(61));
        var late = await scenario.Runtime.Save(AttemptId.Create(started.AttemptId), scenario.Question, student,
            JsonSerializer.SerializeToElement(scenario.GoodAnswer), default);
        await Assert.That(Failure(late)).IsEqualTo(RuntimeErrors.Closed);
        await using var db = await scenario.Db.Open(default);
        var json = await db.QuerySingleAsync<string>("SELECT payload::text FROM outbox WHERE event_type='AttemptFinished'");
        var submitted = (await Assert.That(EventEnvelope.Parse(json).Body).IsTypeOf<AttemptFinished>())!;
        await Assert.That(submitted.FinishedAt).IsEqualTo(started.Deadline);
        await Assert.That(submitted.Reason).IsEqualTo(SubmissionReason.AttemptTimeout);
        await Assert.That(AppJson.Write(submitted.Questions.Single().ContentItems))
            .IsEqualTo(AppJson.Write(started.Questions.Single().ContentItems));
        await Assert.That((submitted.Questions).Single().Answer).IsNull();
    }

    [Test]
    public async Task ManagedAdmissionPersistsAndCountsTwoTabsAsOneStudent() {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("PLATFORM_TEST_POSTGRES")))
            Skip.Test("Set PLATFORM_TEST_POSTGRES to run with PostgreSQL.");
        await using var scenario = await Scenario.Create(navigation: NavigationMode.SharedAndControlled);
        var teacher = UserId.Create(scenario.Teacher);
        var student = UserId.Create(scenario.Students[0]);
        var run = Value(await scenario.Runtime.ChangeRun(scenario.Session, teacher, new(RunAction.Start), default)).Run!;
        await Assert.That(run.JoinCode!).Matches("^[0-9]{6}$");
        await Assert.That(run.CurrentPosition).IsEqualTo(-1);
        await Assert.That(run.Question).IsNull();
        await Assert.That(Failure(await scenario.Runtime.Start(scenario.Session, student, null, default))).IsEqualTo(RuntimeErrors.AdmissionRequired);
        await Assert.That(Failure(await scenario.Runtime.Admit(UserId.Create(Guid.NewGuid()), run.JoinCode, null, default))).IsEqualTo(RuntimeErrors.InvalidAdmission);
        await Assert.That(Failure(await scenario.Runtime.Admit(student, run.JoinCode, Guid.NewGuid(), default))).IsEqualTo(RuntimeErrors.InvalidAdmission);
        await Assert.That(Value(await scenario.Runtime.Admit(student, run.JoinCode, scenario.Session, default))).IsEqualTo(scenario.Session);
        await Assert.That(Value(await scenario.Runtime.Admit(student, run.JoinCode, null, default))).IsEqualTo(scenario.Session);
        await Assert.That(Failure(await scenario.Runtime.Start(scenario.Session, student, null, default))).IsEqualTo(RuntimeErrors.NotReady);

        var firstTab = Guid.NewGuid();
        var secondTab = Guid.NewGuid();
        await scenario.Runtime.TouchPresence(firstTab, scenario.Session, student.Value, default);
        await scenario.Runtime.TouchPresence(secondTab, scenario.Session, student.Value, default);
        var waiting = Value(await scenario.Runtime.GetRuntime(scenario.Session, student, false, default));
        await Assert.That(waiting.AttemptDurationSeconds).IsNull();
        await Assert.That(waiting.Admitted).IsTrue();
        await Assert.That(waiting.ConnectedStudentCount).IsEqualTo(1);
        await Assert.That(waiting.Run!.Question).IsNull();
        await Assert.That(waiting.Run.JoinCode).IsNull();
        await scenario.Runtime.Disconnect(firstTab, default);
        await Assert.That(Value(await scenario.Runtime.GetRuntime(scenario.Session, student, false, default)).ConnectedStudentCount).IsEqualTo(1);

        _ = Value(await scenario.Runtime.ChangeRun(scenario.Session, teacher, new(RunAction.Question, Position: 0), default));
        var denied = UserId.Create(scenario.Students[1]);
        await Assert.That(Value(await scenario.Runtime.GetRuntime(scenario.Session, denied, false, default)).Run!.Question).IsNull();
        await Assert.That(Failure(await scenario.Runtime.Start(scenario.Session, denied, null, default))).IsEqualTo(RuntimeErrors.AdmissionRequired);
        await Assert.That(Value(await scenario.Runtime.Start(scenario.Session, student, null, default)).Questions.Length).IsEqualTo(1);
        _ = Value(await scenario.Runtime.ChangeRun(scenario.Session, teacher, new(RunAction.Finish, run.RunId), default));
        var next = Value(await scenario.Runtime.ChangeRun(scenario.Session, teacher, new(RunAction.Start), default)).Run!;
        await Assert.That(next.JoinCode).IsNotEqualTo(run.JoinCode);
        for (var attempt = 0; attempt < 5; attempt++)
            await Assert.That(Failure(await scenario.Runtime.Admit(denied, run.JoinCode, null, default))).IsEqualTo(RuntimeErrors.InvalidAdmission);
        await Assert.That(Failure(await scenario.Runtime.Admit(denied, next.JoinCode, null, default))).IsEqualTo(RuntimeErrors.TooManyCodes);
        scenario.Clock.Advance(TimeSpan.FromMinutes(1));
        await Assert.That(Value(await scenario.Runtime.Admit(denied, next.JoinCode, null, default))).IsEqualTo(scenario.Session);
    }

    [Test]
    public async Task ManagedQuestionDeadlinePausesResumesAndClosesWithoutSubmittingTheAttempt() {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("PLATFORM_TEST_POSTGRES")))
            Skip.Test("Set PLATFORM_TEST_POSTGRES to run with PostgreSQL.");
        await using var scenario = await Scenario.Create(navigation: NavigationMode.SharedAndControlled, questionSeconds: 10);
        var teacher = UserId.Create(scenario.Teacher);
        var student = UserId.Create(scenario.Students[0]);
        var ready = Value(await scenario.Runtime.ChangeRun(scenario.Session, teacher, new(RunAction.Start), default));
        _ = Value(await scenario.Runtime.Admit(student, ready.Run!.JoinCode, null, default));
        var opened = Value(await scenario.Runtime.ChangeRun(scenario.Session, teacher, new(RunAction.Question, Position: 0), default));
        await Assert.That(opened.Run!.QuestionDeadline).IsEqualTo(scenario.Clock.GetUtcNow().AddSeconds(10));
        await Assert.That(opened.Run.Question!.ExpectedAnswer).IsNull();
        var attempt = AttemptId.Create(Value(await scenario.Runtime.Start(scenario.Session, student, null, default)).AttemptId);
        var answer = JsonSerializer.SerializeToElement(scenario.GoodAnswer);
        await Assert.That(opened.AnsweredStudentCount).IsEqualTo(0);
        _ = Value(await scenario.Runtime.Save(attempt, scenario.Question, student, answer, default));
        var answered = Value(await scenario.Runtime.GetRuntime(scenario.Session, teacher, true, default));
        await Assert.That(answered.AnsweredStudentCount).IsEqualTo(1);
        scenario.Clock.Advance(TimeSpan.FromSeconds(4));
        _ = Value(await scenario.Runtime.ChangeRun(scenario.Session, teacher, new(RunAction.Pause), default));
        scenario.Clock.Advance(TimeSpan.FromMinutes(2));
        var waiting = Value(await scenario.Runtime.GetRuntime(scenario.Session, student, false, default));
        await Assert.That(waiting.AttemptDurationSeconds).IsNull();
        await Assert.That(waiting.Run!.QuestionDeadline).IsNull();
        await Assert.That(waiting.AnsweredStudentCount).IsNull();
        await Assert.That(waiting.Run.QuestionRemainingSeconds).IsEqualTo(6);
        await Assert.That(Failure(await scenario.Runtime.Save(attempt, scenario.Question, student, answer, default))).IsEqualTo(RuntimeErrors.NotReady);
        _ = Value(await scenario.Runtime.ChangeRun(scenario.Session, teacher, new(RunAction.Resume), default));
        var resumed = Value(await scenario.Runtime.GetRuntime(scenario.Session, student, false, default));
        await Assert.That(resumed.Run!.QuestionDeadline).IsEqualTo(scenario.Clock.GetUtcNow().AddSeconds(6));
        scenario.Clock.Advance(TimeSpan.FromSeconds(6));
        await Assert.That(Failure(await scenario.Runtime.Save(attempt, scenario.Question, student, answer, default))).IsEqualTo(RuntimeErrors.QuestionClosed);
        await Assert.That(Failure(await scenario.Runtime.ChangeRun(scenario.Session, teacher,
            new(RunAction.AcceptAnswers, Accepting: true), default))).IsEqualTo(RuntimeErrors.QuestionClosed);
        await scenario.Runtime.ProcessRuntimeClock(default);
        var elapsed = Value(await scenario.Runtime.GetRuntime(scenario.Session, student, false, default));
        await Assert.That(elapsed.StateVersion > resumed.StateVersion).IsTrue();
        await Assert.That(elapsed.Run!.AcceptingAnswers).IsFalse();
        var revealed = Value(await scenario.Runtime.ChangeRun(scenario.Session, teacher, new(RunAction.Reveal), default));
        await Assert.That(revealed.Run!.Question!.ExpectedAnswer!.Value.GetGuid()).IsEqualTo(scenario.GoodAnswer);
        await Assert.That(Value(await scenario.Runtime.Get(attempt, student, default)).FinishedAt).IsNull();
    }

    [Test]
    public async Task PoolRefillSplitsOneHundredAndOneVariantsAndRetriesTheFailedBatchId() {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("PLATFORM_TEST_POSTGRES")))
            Skip.Test("Set PLATFORM_TEST_POSTGRES to run with PostgreSQL.");
        await using var scenario = await Scenario.Create();
        var roster = Enumerable.Range(0, 95).Select(_ => Guid.NewGuid()).ToArray();
        await scenario.Deliver((db, tx) => scenario.Runtime.Apply(
            new SessionPreparationRequested(scenario.Session, 2, TestId.Create(scenario.Version), scenario.Teacher, "Large roster",
                [], roster, null, null, 2, new(ResultVisibilityMode.Visible)), db, tx, default));

        await scenario.Runtime.PlanPool(default);
        await using var db = await scenario.Db.Open(default);
        await Assert.That((await db.QueryAsync<int>("SELECT count FROM variant_batches ORDER BY count")).ToArray().SequenceEqual(new[] { 1, 100 })).IsTrue();

        scenario.Generator.FailNext = true;
        await Assert.That(await scenario.Runtime.FillOneBatch(default)).IsTrue();
        await Assert.That(await scenario.FreeVariants()).IsEqualTo(0);
        var failed = (scenario.Generator.RequestIds).Single();
        var pendingId = await db.QuerySingleAsync<Guid>("SELECT batch_id FROM variant_batches WHERE next_try_at>now()");
        await Assert.That(pendingId).IsEqualTo(failed);
        await db.ExecuteAsync("UPDATE variant_batches SET next_try_at=now()-interval '1 second'");
        await Assert.That(await scenario.Runtime.FillOneBatch(default)).IsTrue();
        await Assert.That(await scenario.Runtime.FillOneBatch(default)).IsTrue();
        await Assert.That(scenario.Generator.RequestIds.GroupBy(id => id).Any(group => group.Key == failed && group.Count() == 2)).IsTrue();
        await Assert.That(await scenario.FreeVariants()).IsEqualTo(101);
        await Assert.That(await scenario.Runtime.FillOneBatch(default)).IsFalse();
    }

    [Test]
    public async Task RemovingSentAttemptsRetainsTheReceiptAndNextAttemptNumber() {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("PLATFORM_TEST_POSTGRES")))
            Skip.Test("Set PLATFORM_TEST_POSTGRES to run with PostgreSQL.");
        await using var scenario = await Scenario.Create();
        var student = UserId.Create(scenario.Students[0]);
        var first = Value(await scenario.Runtime.Start(scenario.Session, student, "keep-receipt", default));
        var source = AttemptId.Create(first.AttemptId);
        await scenario.Runtime.Submit(source, student, default);
        scenario.Clock.Advance(TimeSpan.FromDays(2));

        await scenario.Runtime.PruneSentAttempts(default);
        _ = Value(await scenario.Runtime.Get(source, student, default));

        await scenario.Deliver((db, tx) => PostgresRuntime.MarkSent(db, tx, first.AttemptId, default));
        await scenario.Runtime.PruneSentAttempts(default);
        await Assert.That(Failure(await scenario.Runtime.Get(source, student, default))).IsEqualTo(RuntimeErrors.NotFound);
        await Assert.That(Failure(await scenario.Runtime.Start(scenario.Session, student, "keep-receipt", default))).IsEqualTo(RuntimeErrors.Removed);
        var review = Value(await scenario.Runtime.GetReview(source, student, default));
        await Assert.That(review.Questions.Single().QuestionId).IsEqualTo(scenario.Question);
        await Assert.That(Failure(await scenario.Runtime.GetReview(source, UserId.Create(scenario.Students[1]), default)))
            .IsEqualTo(RuntimeErrors.NotFound);
        var second = Value(await scenario.Runtime.Start(scenario.Session, student, "new-attempt", default));
        await Assert.That(second.AttemptNumber).IsEqualTo(2);
        await Assert.That(second.AttemptId).IsNotEqualTo(first.AttemptId);
    }

    [Test]
    public async Task ExistingAttemptsAndPendingOutboxKeepTheirIdsOnUpgrade() {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("PLATFORM_TEST_POSTGRES")))
            Skip.Test("Set PLATFORM_TEST_POSTGRES to run with PostgreSQL.");
        await using var scenario = await Scenario.Create(legacySchema: true);
        var student = UserId.Create(scenario.Students[0]);
        // Seed the actual old schema without running queries that require the new option columns.
        var test = TestId.Create(scenario.Version);
        var variants = VariantGenerator.Generate(test, Guid.NewGuid(), 3, scenario.Test);
        var attemptId = AttemptId.Create(Guid.NewGuid());
        var started = scenario.Clock.GetUtcNow();
        var deadline = started.AddMinutes(1);
        await using var db = await scenario.Db.Open(default);
        await db.ExecuteAsync("""
            INSERT INTO runtime_tests(test_version_id,name,settings) VALUES(@Version,'Test',CAST(@Settings AS jsonb));
            INSERT INTO session_runtime(session_id,test_version_id,supervisor_id,details_revision,prepared_revision)
                VALUES(@Session,@Version,@Teacher,1,1);
            INSERT INTO participants(session_id,student_id,eligible,attempts_used) VALUES(@Session,@Student,true,1);
            INSERT INTO attempts(attempt_id,session_id,student_id,attempt_number,started_at,deadline,variant)
                VALUES(@Attempt,@Session,@Student,1,@Started,@Deadline,CAST(@Variant AS jsonb));
            INSERT INTO pooled_variants(variant_id,test_version_id,snapshot)
                SELECT (v->>'variantId')::uuid,@Version,v FROM jsonb_array_elements(CAST(@Pool AS jsonb)) v;
            """, new {
            scenario.Session,
            scenario.Version,
            scenario.Teacher,
            Student = student.Value,
            Attempt = attemptId.Value,
            Started = started,
            Deadline = deadline,
            Settings = AppJson.Write(scenario.Test.Settings),
            Variant = AppJson.Write(variants[0]),
            Pool = AppJson.Write(variants[1..])
        });
        await scenario.Deliver((connection, tx) => Outbox.Add(connection, tx,
            TopicNames.SessionUpdated, scenario.Session,
            new SessionParticipantsListChanged(scenario.Session, 1, test, scenario.Teacher, "Test", "Test", [],
                [student.Value], null, null), default));
        await db.ExecuteAsync("""
            UPDATE attempts SET variant=(variant - 'testId') || jsonb_build_object('testVersionId',variant->'testId');
            UPDATE pooled_variants SET snapshot=(snapshot - 'testId') || jsonb_build_object('testVersionId',snapshot->'testId');
            UPDATE outbox SET payload=(payload - 'testId') || jsonb_build_object('testVersionId',payload->'testId')
            WHERE payload ? 'testId';
            """);
        var before = await db.QuerySingleAsync<DateTimeOffset>(
            "SELECT applied_at FROM migrations WHERE name LIKE '%001_runtime.sql'");
        await scenario.ApplyMigrations();
        await scenario.ApplyMigrations();
        await Assert.That(await db.QuerySingleAsync<DateTimeOffset>(
            "SELECT applied_at FROM migrations WHERE name LIKE '%001_runtime.sql'")).IsEqualTo(before);
        var restored = Value(await scenario.Runtime.Get(attemptId, student, default));
        await Assert.That(restored.AttemptId).IsEqualTo(attemptId.Value);
        await Assert.That(restored.Questions[0].QuestionId).IsEqualTo(scenario.Question);
        await Assert.That(restored.Deadline).IsEqualTo(deadline);
        await Assert.That(restored.MonitoringEnabled).IsTrue();
        await Assert.That(restored.CanMonitor).IsTrue();
        await Assert.That(restored.ObfuscationEnabled).IsFalse();
        await Assert.That(await scenario.FreeVariants()).IsEqualTo(2);

        await using var tx = await db.BeginTransactionAsync();
        var pending = (await Outbox.ReadPending(db, tx, default)).Single();
        var eventBody = (await Assert.That(EventEnvelope.Parse(pending.Payload).Body).IsTypeOf<SessionParticipantsListChanged>())!;
        await Assert.That(eventBody.TestId.Value).IsEqualTo(scenario.Version);
        await Assert.That(EventEnvelope.Parse(pending.Payload).EventId).IsEqualTo(pending.EventId);
    }

    private static T Value<T>(ErrOr<T> result) => result is Ok<T> ok
        ? ok.Value : throw new InvalidOperationException($"Expected success, got {result}.");

    private static Err Failure<T>(ErrOr<T> result) => result is Err error
        ? error : throw new InvalidOperationException($"Expected error, got {result}.");

    private sealed class Scenario : IAsyncDisposable
    {
        private readonly string connection = Environment.GetEnvironmentVariable("PLATFORM_TEST_POSTGRES")!;
        private readonly string schema = "taking_test_" + Guid.NewGuid().ToString("N");
        private readonly HttpClient http;
        public PlatformDatabase Db { get; }
        public PostgresRuntime Runtime { get; }
        public ManualTime Clock { get; } = new();
        public VariantHandler Generator { get; }
        public Guid Session { get; } = Guid.NewGuid();
        public Guid Version { get; } = Guid.NewGuid();
        public Guid Teacher { get; } = Guid.NewGuid();
        public Guid Question { get; } = Guid.NewGuid();
        public Guid GoodAnswer { get; } = Guid.NewGuid();
        public Guid[] Students { get; } = [Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()];
        public TestContent Test { get; }

        private Scenario(CorrectAnswersVisibilityMode visibility, NavigationMode navigation, int? questionSeconds, int? attemptSeconds, bool timedPair) {
            Db = new PlatformDatabase(connection, schema);
            Test = new TestContent("PostgreSQL test", Questions:
                [new(Question, "Select a value", 1, QuestionType.SingleChoice,
                    Choices: [new(GoodAnswer, "Yes"), new(Guid.NewGuid(), "No")],
                    ExpectedAnswer: JsonSerializer.SerializeToElement(GoodAnswer), QuestionDurationSeconds: questionSeconds,
                    ContentItems: [new TextItem("first", new("<p>Вопрос</p>")), new CodeItem("second", new("x = 1", "python"))])],
                Structure: [new(Guid.NewGuid(), SlotKind.Fixed, [Question])],
                Settings: new(Navigation: navigation, AttemptDurationSeconds: navigation == NavigationMode.SharedAndControlled ? null : attemptSeconds, CorrectAnswersVisibility: new(visibility)));
            if (timedPair) {
                var second = Guid.NewGuid();
                var first = Test.Questions![0];
                Test = Test with {
                    Questions = [first, first with { QuestionId = second }],
                    Structure = [new(Guid.NewGuid(), SlotKind.Fixed, [Question], QuestionDurationSeconds: 5),
                        new(Guid.NewGuid(), SlotKind.Random, [second], QuestionDurationSeconds: 8)]
                };
            }
            Generator = new VariantHandler(Version, Test);
            http = new HttpClient(Generator) { BaseAddress = new Uri("http://tests-storage") };
            Runtime = FreshRuntime();
        }

        public PostgresRuntime FreshRuntime() {
            return new PostgresRuntime(Db, new TestStorageClient(http), Clock);
        }

        public static async Task<Scenario> Create(CorrectAnswersVisibilityMode visibility = CorrectAnswersVisibilityMode.Never,
            NavigationMode navigation = NavigationMode.FreeNavigation, int? questionSeconds = null, bool legacySchema = false, int? attemptSeconds = 60,
            bool timedPair = false) {
            var scenario = new Scenario(visibility, navigation, questionSeconds, attemptSeconds, timedPair);
            try {
                await scenario.ApplyMigrations(legacySchema);
                if (legacySchema) return scenario;
                await scenario.Deliver((db, tx) => scenario.Runtime.Apply(
                    new TestCreated(TestId.Create(scenario.Version), Guid.NewGuid(), DraftTestId.Create(Guid.NewGuid()),
                        scenario.Teacher, scenario.Test.Name!, scenario.Clock.GetUtcNow(), scenario.Test.Settings!), db, tx, default));
                await scenario.Deliver((db, tx) => scenario.Runtime.Apply(
                    new SessionPreparationRequested(scenario.Session, 1, TestId.Create(scenario.Version), scenario.Teacher, "Test run",
                        [], scenario.Students, null, null, 2, new(ResultVisibilityMode.Visible)), db, tx, default));
                return scenario;
            }
            catch {
                await scenario.DisposeAsync();
                throw;
            }
        }

        public async Task ApplyMigrations(bool legacyOnly = false) {
            var assembly = typeof(PostgresRuntime).Assembly;
            var migrations = new List<Migration>();
            foreach (var migration in assembly.GetManifestResourceNames().Where(name => name.EndsWith(".sql", StringComparison.Ordinal))) {
                if (legacyOnly && !migration.EndsWith("001_runtime.sql", StringComparison.Ordinal)) continue;
                using var stream = assembly.GetManifestResourceStream(migration)!;
                using var reader = new StreamReader(stream);
                migrations.Add(new(migration, await reader.ReadToEndAsync()));
            }
            await Db.Migrate(migrations, default);
        }

        public async Task Deliver(Func<NpgsqlConnection, NpgsqlTransaction, Task> handle) {
            await using var db = await Db.Open(default);
            await using var tx = await db.BeginTransactionAsync();
            await handle(db, tx);
            await tx.CommitAsync();
        }

        public async Task<int> FreeVariants() {
            await using var db = await Db.Open(default);
            return await db.ExecuteScalarAsync<int>("SELECT count(*)::int FROM pooled_variants");
        }

        public async ValueTask DisposeAsync() {
            Runtime.Dispose();
            await Db.DisposeAsync();
            http.Dispose();
            await using var db = new NpgsqlConnection(connection);
            await db.OpenAsync();
            await db.ExecuteAsync($"DROP SCHEMA IF EXISTS {schema} CASCADE");
        }
    }

    private sealed class ManualTime : TimeProvider
    {
        private DateTimeOffset now = DateTimeOffset.UnixEpoch + TimeSpan.FromDays(20000);
        public override DateTimeOffset GetUtcNow() => now;
        public void Advance(TimeSpan amount) => now += amount;
    }

    private sealed class VariantHandler(Guid version, TestContent test) : HttpMessageHandler
    {
        public List<int> RequestCounts { get; } = [];
        public List<Guid> RequestIds { get; } = [];
        public bool FailNext { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) {
            var batch = await request.Content!.ReadFromJsonAsync<VariantBatchRequest>(AppJson.Options, ct);
            RequestCounts.Add(batch!.Count);
            RequestIds.Add(batch.BatchId);
            if (FailNext) {
                FailNext = false;
                return new(HttpStatusCode.ServiceUnavailable);
            }
            return new(HttpStatusCode.OK) {
                Content = JsonContent.Create(new VariantBatchResponse(true, test.Name!, test.Settings!,
                    VariantGenerator.Generate(TestId.Create(version), batch.BatchId, batch.Count, test)), options: AppJson.Options)
            };
        }
    }
}