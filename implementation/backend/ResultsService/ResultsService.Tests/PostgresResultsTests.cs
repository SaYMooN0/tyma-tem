using Dapper;
using Microsoft.Extensions.DependencyInjection;
using ResultsService.Core;
using ResultsService.Database;
using ResultsService.Messaging;
using Shared.Domain.Errors;
using Shared.Domain.Ids;
using Shared.Domain.Tests;
using Shared.Domain.Users;
using Shared.Infrastructure.Kafka;
using Shared.Infrastructure.Postgres;
using Shared.IntegrationEvents;

namespace ResultsService.Tests;

public sealed class PostgresResultsTests
{
    [Test]
    public async Task OutOfOrderEventsConvergeAndARegradePreservesTeacherSelection() {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("PLATFORM_TEST_POSTGRES")))
            Skip.Test("Set PLATFORM_TEST_POSTGRES to run with PostgreSQL.");
        var connectionString = Environment.GetEnvironmentVariable("PLATFORM_TEST_POSTGRES")!;
        var schema = $"test_results_{Guid.NewGuid():N}";
        await using var database = new PlatformDatabase(connectionString, schema);
        using var services = new ServiceCollection()
            .AddLogging().AddSingleton(database).AddSingleton(TimeProvider.System)
            .AddDatabase().AddMessaging().BuildServiceProvider();
        await database.Migrate(services.GetServices<Migration>(), CancellationToken.None);

        var repository = services.GetRequiredService<IResultsRepository>();
        var consumer = services.GetRequiredService<IKafkaEventHandler>();
        var now = DateTimeOffset.UtcNow;
        var owner = UserId.Create(Guid.NewGuid());
        var student = UserId.Create(Guid.NewGuid());
        var otherStudent = UserId.Create(Guid.NewGuid());
        var session = SessionId.Create(Guid.NewGuid());
        var testId = TestId.Create(Guid.NewGuid());
        var first = AttemptId.Create(Guid.NewGuid());
        var second = AttemptId.Create(Guid.NewGuid());
        var ct = CancellationToken.None;

        try {
            await Deliver(new SessionTimeChanged(session.Value, 3, now.AddMinutes(-5), now));
            await Deliver(new SessionFinished(session.Value, now, 2));
            var question = Guid.NewGuid();
            await Deliver(new AttemptGraded(second.Value, session.Value, student.Value, 2, 8m, 10m, now, new() { [question] = 8m }));
            await Deliver(new AttemptGraded(second.Value, session.Value, student.Value, 1, 1m, 10m, now));

            var hiddenHistory = (await repository.FindStudent(student, ct)).Single();
            await Assert.That(ResultRules.CanShowGrades(hiddenHistory.Session.Visibility, now)).IsFalse();
            await Assert.That(hiddenHistory.Session.ReceivedSubmissions).IsEqualTo(0);

            await Deliver(new NewUserAdded(student.Value, UserRole.Student, "ЭФБО-01-24"));
            var roster = new SessionParticipantsListChanged(session.Value, 2, testId, owner.Value, "Сессия",
                "Тест", ["ЭФБО-01-24"], [student.Value, otherStudent.Value], null, null);
            await Deliver(roster);
            await Deliver(roster with { SessionRevision = 9 });
            await Deliver(roster with { SessionRevision = 8, ParticipantIds = [student.Value] });
            await Deliver(new SessionPreparationRequested(session.Value, 2, testId, owner.Value, "Сессия",
                ["ЭФБО-01-24"], [], null, null, 2, new(ResultVisibilityMode.VisibleAfterDate, now.AddMinutes(1))));

            var partial = Session(await repository.FindSession(session, owner, ct));
            await Assert.That(partial.Session.TestId).IsEqualTo(testId);
            await Assert.That(partial.Participants.Length).IsEqualTo(2);
            await Assert.That(partial.Participants.Single(p => p.Student == student).GroupId?.Value).IsEqualTo("ЭФБО-01-24");
            await Assert.That(partial.Session.StartsAt).IsNotNull();
            var revisedStart = DateTimeOffset.FromUnixTimeSeconds(now.ToUnixTimeSeconds()).AddMinutes(10);
            await Deliver(new SessionTimeChanged(session.Value, 4, revisedStart, revisedStart.AddMinutes(5)));
            await Deliver(roster with { SessionRevision = 10, StartsAt = now.AddHours(-2) });
            var afterReschedule = Session(await repository.FindSession(session, owner, ct));
            await Assert.That(afterReschedule.Session.StartsAt).IsEqualTo(revisedStart);
            await Assert.That(ResultRules.IsFinalized(partial.Session.ExpectedSubmissions, partial.Session.ReceivedSubmissions)).IsFalse();
            await Assert.That(await repository.FindSession(session, UserId.Create(Guid.NewGuid()), ct) is Err { Kind: ErrKind.NotFound }).IsTrue();

            var firstSubmission = Submission(first, 1);
            await Deliver(firstSubmission);
            await Deliver(firstSubmission);
            var afterDuplicate = Session(await repository.FindSession(session, owner, ct));
            await Assert.That(afterDuplicate.Session.ReceivedSubmissions).IsEqualTo(1);
            await Deliver(Submission(second, 2));
            await Deliver(new AttemptGraded(first.Value, session.Value, student.Value, 1, 3m, 10m, now));

            var complete = Session(await repository.FindSession(session, owner, ct));
            await Assert.That(ResultRules.IsFinalized(complete.Session.ExpectedSubmissions, complete.Session.ReceivedSubmissions)).IsTrue();
            var participant = complete.Participants.Single(p => p.Student == student);
            await Assert.That(ResultRules.Select(participant.Attempts, participant.Override)?.Grade?.Score).IsEqualTo(8m);
            await Assert.That(complete.Participants.Single(p => p.Student == otherStudent).Attempts).IsEmpty();

            var wrongStudent = await repository.Select(session, owner, otherStudent, second, ct);
            await Assert.That(wrongStudent is Err { Code: "invalid_attempt_selection" }).IsTrue();

            var selected = await repository.Select(session, owner, student, first, ct);
            await Assert.That(selected is Ok<ResultParticipant>).IsTrue();
            await Deliver(new AttemptGraded(first.Value, session.Value, student.Value, 2, 4m, 10m, now));
            var history = (await repository.FindStudent(student, ct)).Single();
            await Assert.That(ResultRules.CanShowGrades(history.Session.Visibility, now)).IsFalse();
            await Assert.That(ResultRules.CanShowGrades(history.Session.Visibility, now.AddMinutes(1))).IsTrue();
            await Assert.That(history.Participant.Override).IsEqualTo(first);
            var detailed = history.Participant.Attempts.Single(attempt => attempt.Id == second);
            await Assert.That(detailed.QuestionScores![question]).IsEqualTo(8m);
            await Assert.That(ResultRules.Select(history.Participant.Attempts, history.Participant.Override)?.Grade?.Score).IsEqualTo(4m);
        }
        finally {
            await using var db = await database.Open(ct);
            await db.ExecuteAsync($"DROP SCHEMA {schema} CASCADE");
        }

        AttemptFinished Submission(AttemptId attempt, int number) => new(attempt.Value, session.Value, testId,
            student.Value, owner.Value, number, now.AddMinutes(-1), now, SubmissionReason.Manual, []);

        async Task Deliver(IntegrationEvent body) {
            await using var db = await database.Open(ct);
            await using var tx = await db.BeginTransactionAsync(ct);
            await consumer.Handle(EventEnvelope.Parse(EventEnvelope.Write(Guid.NewGuid(), now, body)), db, tx, ct);
            await tx.CommitAsync(ct);
        }
    }

    private static SessionResults Session(ErrOr<SessionResults> result) =>
        result is Ok<SessionResults> session ? session.Value : throw new InvalidOperationException("Expected session results.");
}