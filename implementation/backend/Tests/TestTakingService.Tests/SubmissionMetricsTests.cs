using Dapper;
using Shared.Domain.Ids;
using Shared.Domain.Tests;
using Shared.IntegrationEvents;

namespace Platform.Tests;

public sealed partial class RuntimePostgresTests
{
    [Test]
    public async Task MetricsUseTheActualCutoffAndCoalesceArchivedRetriesAndAutomaticSubmissions(CancellationToken ct) {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("PLATFORM_TEST_POSTGRES")))
            Skip.Test("Set PLATFORM_TEST_POSTGRES to run with PostgreSQL.");
        await using var scenario = await Scenario.Create();
        var teacher = UserId.Create(scenario.Teacher);
        var other = UserId.Create(Guid.NewGuid());
        var runtime = scenario.Runtime;
        var first = UserId.Create(scenario.Students[0]);
        var submitted = Value(await runtime.Start(scenario.Session, first, null, ct));
        _ = Value(await runtime.Submit(AttemptId.Create(submitted.AttemptId), first, ct));
        _ = Value(await runtime.Start(scenario.Session, first, null, ct));
        _ = Value(await runtime.Start(scenario.Session, UserId.Create(scenario.Students[1]), null, ct));
        var last = Value(await runtime.Start(scenario.Session, UserId.Create(scenario.Students[2]), null, ct));
        await Assert.That(await runtime.SubmissionMetrics(teacher, ct)).IsEmpty();
        var cutoff = scenario.Clock.GetUtcNow().AddSeconds(30);
        scenario.Clock.Advance(TimeSpan.FromSeconds(45));
        await scenario.Deliver((db, tx) => runtime.Apply(
            new SessionFinishRequested(scenario.Session, 1, cutoff, SessionFinishReason.Manual), db, tx, ct));
        var before = (await runtime.SubmissionMetrics(teacher, ct)).Single();
        await Assert.That(before is { Started: 3, Accepted: 3, Pilot: false }).IsTrue();
        await Assert.That(before.ClosedAt).IsEqualTo(cutoff);
        await Assert.That(await runtime.SubmissionMetrics(other, ct)).IsEmpty();
        await Assert.That(await runtime.SetSubmissionPilot(other, scenario.Session, true, ct)).IsFalse();
        await Assert.That(await runtime.SetSubmissionPilot(teacher, scenario.Session, true, ct)).IsTrue();
        await using var db = await scenario.Db.Open(ct);
        // Delivery lag must not widen the cutoff, even after moving every attempt into the archive.
        await db.ExecuteAsync("""
            UPDATE attempts SET sent=true;
            UPDATE attempts SET finished_at=finished_at+interval '1 second' WHERE attempt_id=@Id
            """, new { Id = last.AttemptId });
        scenario.Clock.Advance(TimeSpan.FromDays(2));
        await runtime.PruneSentAttempts(ct);
        await Assert.That(await db.ExecuteScalarAsync<int>("SELECT count(*)::int FROM attempt_history")).IsEqualTo(4);
        var after = (await runtime.SubmissionMetrics(teacher, ct)).Single();
        await Assert.That(after is { Started: 3, Accepted: 2, Pilot: true }).IsTrue();
    }

    [Test]
    public async Task CancellationEvenWithAutoSubmissionIsExcludedFromMetrics(CancellationToken ct) {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("PLATFORM_TEST_POSTGRES")))
            Skip.Test("Set PLATFORM_TEST_POSTGRES to run with PostgreSQL.");
        await using var scenario = await Scenario.Create();
        var teacher = UserId.Create(scenario.Teacher);
        _ = Value(await scenario.Runtime.Start(scenario.Session, UserId.Create(scenario.Students[0]), null, ct));
        await scenario.Deliver((db, tx) => scenario.Runtime.Apply(
            new SessionCancelled(scenario.Session, 2, scenario.Clock.GetUtcNow()), db, tx, ct));
        await Assert.That(await scenario.Runtime.SubmissionMetrics(teacher, ct)).IsEmpty();
        await Assert.That(await scenario.Runtime.SetSubmissionPilot(teacher, scenario.Session, true, ct)).IsFalse();
    }
}
