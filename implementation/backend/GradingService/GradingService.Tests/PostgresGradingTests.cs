using Dapper;
using GradingService.Core;
using GradingService.Database;
using GradingService.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Shared.Domain.Errors;
using Shared.Domain.Ids;
using Shared.Domain.Serialization;
using Shared.Domain.Tests;
using Shared.Infrastructure.Kafka;
using Shared.Infrastructure.Postgres;
using Shared.IntegrationEvents;

namespace GradingService.Tests;

public sealed class PostgresGradingTests
{
    [Test]
    public async Task EarlierMonitoringAndReplayedSubmissionPreserveAnEditedGradeAndOutboxVersion() {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("PLATFORM_TEST_POSTGRES")))
            Skip.Test("Set PLATFORM_TEST_POSTGRES to run with PostgreSQL.");
        var connectionString = Environment.GetEnvironmentVariable("PLATFORM_TEST_POSTGRES")!;
        var schema = $"test_grading_{Guid.NewGuid():N}";
        await using var database = new PlatformDatabase(connectionString, schema);
        using var services = new ServiceCollection()
            .AddLogging().AddSingleton(database).AddSingleton(TimeProvider.System)
            .AddDatabase().AddMessaging().BuildServiceProvider();
        await database.Migrate(services.GetServices<Migration>(), CancellationToken.None);

        var repository = services.GetRequiredService<IGradingRepository>();
        var consumer = services.GetRequiredService<IKafkaEventHandler>();
        var now = DateTimeOffset.UtcNow;
        var question = QuestionScoringTests.Create(QuestionType.FreeInput, GradingMode.Manual, "answer") with {
            ContentItems = [new TextItem("a", new("<p>Вопрос</p>")), new FormulaItem("b", new("x^2"))]
        };
        var submission = new AttemptFinished(Guid.NewGuid(), Guid.NewGuid(), TestId.Create(Guid.NewGuid()), Guid.NewGuid(),
            Guid.NewGuid(), 1, now.AddMinutes(-1), now, SubmissionReason.Manual, [question]);
        var attemptId = AttemptId.Create(submission.AttemptId);
        var teacher = UserId.Create(submission.SupervisorId);
        var stranger = UserId.Create(Guid.NewGuid());
        var logId = Guid.NewGuid();

        try {
            await Deliver(new MonitoringLogsGathered(submission.AttemptId, submission.SessionId,
                submission.StudentId, logId, MonitoringLogStatus.Ready, 3, now));
            await Assert.That(await repository.Find(attemptId, teacher, CancellationToken.None) is Err { Kind: ErrKind.NotFound }).IsTrue();

            await Deliver(submission);
            var ungraded = Card(await repository.Find(attemptId, teacher, CancellationToken.None));
            await Assert.That(ungraded.Work.Grade).IsNull();
            await Assert.That(ungraded.Monitoring?.LogId).IsEqualTo(logId);
            await Assert.That(await OutboxCount()).IsEqualTo(0);

            var grades = new ManualGrade[] { new(question.QuestionId, 4m) };
            var unauthorized = await repository.Save(attemptId, stranger, grades, ungraded.Work.Revision, CancellationToken.None);
            await Assert.That(unauthorized is Err { Kind: ErrKind.NotFound }).IsTrue();
            await Assert.That(await OutboxCount()).IsEqualTo(0);

            var concurrent = await Task.WhenAll(
                repository.Save(attemptId, teacher, grades, ungraded.Work.Revision, CancellationToken.None),
                repository.Save(attemptId, teacher, grades, ungraded.Work.Revision, CancellationToken.None));
            foreach (var result in concurrent) await Assert.That(Card(result).Work.Grade?.Version).IsEqualTo(1);
            await Assert.That(await OutboxCount()).IsEqualTo(1);

            var corrected = await repository.Save(attemptId, teacher,
                [new ManualGrade(question.QuestionId, 5m)], 1, CancellationToken.None);
            await Assert.That(Card(corrected).Work.Grade?.Version).IsEqualTo(2);

            await Deliver(submission);
            var persisted = Card(await repository.Find(attemptId, teacher, CancellationToken.None));
            await Assert.That(persisted.Work.Grade?.Version).IsEqualTo(2);
            await Assert.That(persisted.Work.Grade?.Score).IsEqualTo(5m);
            await Assert.That(persisted.Work.Submission.TestId).IsEqualTo(submission.TestId);
            await Assert.That(AppJson.Write(persisted.Work.Submission.Questions.Single().ContentItems))
                .IsEqualTo(AppJson.Write(question.ContentItems));
            await Assert.That(await OutboxCount()).IsEqualTo(2);
        }
        finally {
            await using var db = await database.Open(CancellationToken.None);
            await db.ExecuteAsync($"DROP SCHEMA {schema} CASCADE");
        }

        async Task Deliver(IntegrationEvent body) {
            await using var db = await database.Open(CancellationToken.None);
            await using var tx = await db.BeginTransactionAsync();
            await consumer.Handle(EventEnvelope.Parse(EventEnvelope.Write(Guid.NewGuid(), now, body)), db, tx, CancellationToken.None);
            await tx.CommitAsync();
        }

        async Task<int> OutboxCount() {
            await using var db = await database.Open(CancellationToken.None);
            return await db.ExecuteScalarAsync<int>("SELECT count(*)::int FROM outbox");
        }
    }

    [Test]
    public async Task GradingWorkStoredBeforeTheUpgradeCanBeReadAndEdited() {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("PLATFORM_TEST_POSTGRES")))
            Skip.Test("Set PLATFORM_TEST_POSTGRES to run with PostgreSQL.");
        var connectionString = Environment.GetEnvironmentVariable("PLATFORM_TEST_POSTGRES")!;
        var schema = $"test_grading_{Guid.NewGuid():N}";
        await using var database = new PlatformDatabase(connectionString, schema);
        using var services = new ServiceCollection()
            .AddSingleton(database).AddSingleton(TimeProvider.System).AddDatabase().BuildServiceProvider();
        var ct = CancellationToken.None;
        await database.Migrate(services.GetServices<Migration>(), ct);

        var repository = services.GetRequiredService<IGradingRepository>();
        var attemptId = Guid.NewGuid();
        var ownerId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        var studentId = Guid.NewGuid();
        var testVersionId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var question = QuestionScoringTests.Create(QuestionType.FreeInput, GradingMode.Manual, "answer");
        var oldWork = AppJson.Write(new {
            Submission = new {
                AttemptId = attemptId,
                SessionId = sessionId,
                StudentId = studentId,
                SupervisorId = ownerId,
                TestVersionId = testVersionId,
                AttemptNumber = 1,
                StartedAt = now.AddMinutes(-1),
                FinishedAt = now,
                Reason = "Manual",
                Questions = new[] { question }
            },
            Points = new[] { 4m },
            Grade = new { Version = 1, Score = 4m, MaxScore = question.MaxScore, GradedAt = now }
        });

        await using var db = await database.Open(ct);
        try {
            await db.ExecuteAsync(new CommandDefinition("""
                INSERT INTO attempt_grading (attempt_id, session_id, student_id, supervisor_id, work)
                VALUES (@AttemptId, @SessionId, @StudentId, @SupervisorId, CAST(@Work AS jsonb))
                """, new { AttemptId = attemptId, SessionId = sessionId, StudentId = studentId, SupervisorId = ownerId, Work = oldWork },
                cancellationToken: ct));

            var id = AttemptId.Create(attemptId);
            var teacher = UserId.Create(ownerId);
            var prior = Card(await repository.Find(id, teacher, ct));
            await Assert.That(prior.Work.Submission.TestId.Value).IsEqualTo(testVersionId);
            await Assert.That(prior.Work.Grade?.Score).IsEqualTo(4m);
            await Assert.That(prior.Work.Revision).IsEqualTo(0);
            var updated = Card(await repository.Save(id, teacher, [new(question.QuestionId, 5m)], prior.Work.Revision, ct));
            await Assert.That(updated.Work.Grade?.Version).IsEqualTo(2);
            await Assert.That(updated.Work.Grade?.Score).IsEqualTo(5m);
        }
        finally {
            await db.ExecuteAsync($"DROP SCHEMA {schema} CASCADE");
        }
    }

    [Test]
    public async Task ParallelPartialReviewsOnlyCommitOneChangeAndRejectStalePublishedCorrections() {
        var connectionString = Environment.GetEnvironmentVariable("PLATFORM_TEST_POSTGRES");
        if (string.IsNullOrWhiteSpace(connectionString))
            Skip.Test("Set PLATFORM_TEST_POSTGRES to run with PostgreSQL.");
        var schema = $"test_grading_{Guid.NewGuid():N}";
        await using var database = new PlatformDatabase(connectionString!, schema);
        using var services = new ServiceCollection()
            .AddLogging().AddSingleton(database).AddSingleton(TimeProvider.System)
            .AddDatabase().AddMessaging().BuildServiceProvider();
        var ct = CancellationToken.None;
        await database.Migrate(services.GetServices<Migration>(), ct);
        var repository = services.GetRequiredService<IGradingRepository>();
        var now = DateTimeOffset.UtcNow;
        var first = QuestionScoringTests.Create(QuestionType.FreeInput, GradingMode.Manual, "a");
        var second = QuestionScoringTests.Create(QuestionType.FreeInput, GradingMode.Manual, "b");
        var submission = new AttemptFinished(Guid.NewGuid(), Guid.NewGuid(), TestId.Create(Guid.NewGuid()), Guid.NewGuid(),
            Guid.NewGuid(), 1, now.AddMinutes(-1), now, SubmissionReason.Manual, [first, second]);
        var attempt = AttemptId.Create(submission.AttemptId);
        var teacher = UserId.Create(submission.SupervisorId);
        await using var db = await database.Open(ct);
        try {
            await using (var tx = await db.BeginTransactionAsync(ct)) {
                var consumer = services.GetRequiredService<IKafkaEventHandler>();
                await consumer.Handle(EventEnvelope.Parse(EventEnvelope.Write(Guid.NewGuid(), now, submission)), db, tx, ct);
                await tx.CommitAsync(ct);
            }
            var original = Card(await repository.Find(attempt, teacher, ct)).Work;
            var writes = await Task.WhenAll(
                repository.Save(attempt, teacher, [new(first.QuestionId, 1m)], original.Revision, ct),
                repository.Save(attempt, teacher, [new(first.QuestionId, 0m)], original.Revision, ct));
            await Assert.That(writes.Count(r => r is Err { Kind: ErrKind.Conflict })).IsEqualTo(1);
            var winner = Card(writes.Single(r => r is Ok<GradingCard>)).Work;
            await Assert.That(winner.Revision).IsEqualTo(1);
            await Assert.That(winner.Grade).IsNull();
            await Assert.That(await db.ExecuteScalarAsync<int>("SELECT count(*)::int FROM outbox")).IsEqualTo(0);

            var final = Card(await repository.Save(attempt, teacher, [new(second.QuestionId, 2m)], winner.Revision, ct)).Work;
            await Assert.That(final.Revision).IsEqualTo(2);
            await Assert.That(final.Grade?.Version).IsEqualTo(1);
            var stale = await repository.Save(attempt, teacher, [new(second.QuestionId, 3m)], winner.Revision, ct);
            await Assert.That(stale is Err { Code: "grading_conflict" }).IsTrue();
            var persisted = Card(await repository.Find(attempt, teacher, ct)).Work;
            await Assert.That(persisted.Points[0]).IsEqualTo(winner.Points[0]);
            await Assert.That(persisted.Points[1]).IsEqualTo(2m);
            await Assert.That(await db.ExecuteScalarAsync<int>("SELECT count(*)::int FROM outbox")).IsEqualTo(1);
        }
        finally {
            await db.ExecuteAsync($"DROP SCHEMA {schema} CASCADE");
        }
    }

    private static GradingCard Card(ErrOr<GradingCard> result) =>
        result is Ok<GradingCard> card ? card.Value : throw new InvalidOperationException("Expected a grading card.");
}