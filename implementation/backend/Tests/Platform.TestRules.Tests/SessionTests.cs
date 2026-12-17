using System.Text.Json.Nodes;
using Dapper;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using SessionsService.Core;
using SessionsService.Database;
using Shared.Domain.Errors;
using Shared.Domain.Ids;
using Shared.Domain.Tests;
using Shared.Infrastructure.Postgres;
using Shared.IntegrationEvents;

namespace Platform.Tests;

public sealed class SessionTests
{
    private static Task<SessionTest?> GetTest() => Task.FromResult<SessionTest?>(new("Тест", new()));

    [Test]
    public Task SessionsPreserveTestNameAndModeWithoutExposingTheRoster(CancellationToken ct) =>
        WithSessions(ct, async (store, database) => {
            var teacher = UserId.Create(Guid.NewGuid());
            var student = UserId.Create(Guid.NewGuid());
            var other = UserId.Create(Guid.NewGuid());
            var test = TestId.Create(Guid.NewGuid());
            var request = new NewSession(test, "Семинар", ["ЭФБО-01-24"], [student.Value],
                new(SessionTimeMode.Manual), new(SessionTimeMode.Manual), 2);
            var result = await store.Create(request, teacher, GetTest, ct);
            await Assert.That(await store.HasOpenSessions(test, ct)).IsTrue();
            if (result is not Ok<SessionDetails> created) throw new InvalidOperationException("Session unavailable.");
            var id = SessionId.Create(created.Value.SessionId);
            var row = (await store.List(student, false, null, test, null, null, ct)).Single();
            await Assert.That(row.TestName).IsEqualTo("Тест");
            await Assert.That(row.MonitoringEnabled).IsTrue();
            await Assert.That(row.ObfuscationEnabled).IsFalse();
            await Assert.That(row.OptionsLocked).IsFalse();
            await Assert.That(row.Navigation).IsEqualTo(NavigationMode.FreeNavigation);
            await Assert.That(row.GroupIds).IsEmpty();
            await Assert.That(row.StudentIds).IsEmpty();
            await Assert.That(await store.Find(id, other, true, null, ct) is Err).IsTrue();
            await Assert.That(await store.Find(id, other, false, null, ct) is Err).IsTrue();
            await Assert.That(await store.Command(id, other, SessionCommand.Start, ct) is Err).IsTrue();
            await using var db = await database.Open(ct);
            await db.ExecuteAsync("UPDATE sessions SET test_name=NULL,navigation=NULL");
            await Assert.That((await store.MissingCatalogEntries(ct)).Single()).IsEqualTo(test);
            await store.FillCatalogEntry(test, "Тест", NavigationMode.FreeNavigation, ct);
            await Assert.That(await store.MissingCatalogEntries(ct)).IsEmpty();
            var owned = (await store.List(teacher, true, null, test, null, null, ct)).Single();
            await Assert.That(owned.TestName).IsEqualTo(row.TestName);
            await Assert.That(owned.Navigation).IsEqualTo(row.Navigation);
            await Assert.That(owned.StudentIds.Single()).IsEqualTo(student.Value);
            await Assert.That(await db.ExecuteScalarAsync<int>("SELECT count(*)::int FROM outbox")).IsEqualTo(1);
        });

    [Test]
    public async Task LegacyScheduleAndPreparationKeepMonitoringWithoutObfuscation() {
        static IntegrationEvent Legacy(IntegrationEvent message) {
            var body = EventEnvelope.Write(Guid.NewGuid(), DateTimeOffset.UnixEpoch, message);
            var json = JsonNode.Parse(body)!.AsObject();
            json.Remove("monitoringEnabled");
            json.Remove("obfuscationEnabled");
            json.Remove("blockSuspiciousActions");
            return EventEnvelope.Parse(json.ToJsonString()).Body;
        }

        var session = Guid.NewGuid();
        var test = TestId.Create(Guid.NewGuid());
        var teacher = Guid.NewGuid();
        var planned = Legacy(new SessionScheduled(session, 1, test, teacher, "Тест", [], [], null, null, null));
        var opening = Legacy(new SessionPreparationRequested(session, 1, test, teacher, "Тест", [], [], null, null,
            null, new(ResultVisibilityMode.Visible)));
        await Assert.That(planned is SessionScheduled { MonitoringEnabled: true, ObfuscationEnabled: false, BlockSuspiciousActions: false }).IsTrue();
        await Assert.That(opening is SessionPreparationRequested { MonitoringEnabled: true, ObfuscationEnabled: false, BlockSuspiciousActions: false }).IsTrue();
    }

    [Test]
    public async Task OptionsLockAtTheStartAndOnClosure() {
        var now = DateTimeOffset.UnixEpoch;
        var future = now.AddMinutes(1);
        await Assert.That(SessionTimes.OptionsLocked(SessionStatus.Open, false, future, null, now)).IsFalse();
        await Assert.That(SessionTimes.OptionsLocked(SessionStatus.Open, false, now, null, now)).IsTrue();
        await Assert.That(SessionTimes.OptionsLocked(SessionStatus.Open, false, null, now, now)).IsTrue();
        await Assert.That(SessionTimes.OptionsLocked(SessionStatus.Open, true, null, future, now)).IsTrue();
        await Assert.That(SessionTimes.OptionsLocked(SessionStatus.Cancelled, false, null, null, now)).IsTrue();
    }

    [Test]
    public Task SessionOptionsPersistAndLockAtManualStart(CancellationToken ct) =>
        WithSessions(ct, async (store, database) => {
            var teacher = UserId.Create(Guid.NewGuid());
            var request = new NewSession(TestId.Create(Guid.NewGuid()), "Семинар", [], [],
                new(SessionTimeMode.Manual), new(SessionTimeMode.Manual), 2);
            var invalid = await store.Create(request, teacher, GetTest, ct);
            await Assert.That(invalid is Err { Kind: ErrKind.Validation }).IsTrue();
            var valid = request with { GroupIds = ["ЭФБО-01-24"] };
            var created = Value(await store.Create(valid, teacher, GetTest, ct));
            var id = SessionId.Create(created.SessionId);
            var patch = new SessionChanges(null, null, null, null, null);
            Task<ErrOr<SessionDetails>> Change(SessionChanges changes) => store.Update(id, teacher, changes, ct);

            var empty = await Change(patch with { GroupIds = [] });
            await Assert.That(empty is Err { Kind: ErrKind.Validation }).IsTrue();
            var excessive = await Change(patch with { AttemptLimit = new(10001) });
            await Assert.That(excessive is Err { Kind: ErrKind.Validation }).IsTrue();
            var updated = Value(await Change(patch with { MonitoringEnabled = false, ObfuscationEnabled = true, BlockSuspiciousActions = true }));
            await Assert.That(updated.MaxAttempts).IsEqualTo(2);
            await Assert.That(updated.Revision).IsEqualTo(2);
            var unlimited = Value(await Change(patch with { AttemptLimit = new(null) }));
            await Assert.That(unlimited.MaxAttempts).IsNull();
            await Assert.That(unlimited.MonitoringEnabled).IsFalse();
            await Assert.That(unlimited.ObfuscationEnabled).IsTrue();
            await Assert.That(unlimited.BlockSuspiciousActions).IsTrue();

            var started = Value(await store.Command(id, teacher, SessionCommand.Start, ct));
            await Assert.That(started.OptionsLocked).IsTrue();
            var denied = new[] {
                patch with { AttemptLimit = new(1) },
                patch with { MonitoringEnabled = true },
                patch with { ObfuscationEnabled = false },
                patch with { BlockSuspiciousActions = false },
                patch with { Start = new(SessionTimeMode.Scheduled, DateTimeOffset.UtcNow.AddHours(1)) }
            };
            foreach (var change in denied)
                await Assert.That(await Change(change) is Err { Code: "session_options_locked" }).IsTrue();
            var same = Value(await Change(patch with { AttemptLimit = new(null), MonitoringEnabled = false }));
            await Assert.That(same.Revision).IsEqualTo(3);
            var added = Value(await Change(patch with { StudentIds = [Guid.NewGuid()] }));
            await Assert.That(added.Revision).IsEqualTo(4);

            await using var db = await database.Open(ct);
            var messages = (await db.QueryAsync<string>("SELECT payload::text FROM outbox ORDER BY sequence"))
                .Select(payload => EventEnvelope.Parse(payload).Body).ToArray();
            await Assert.That(messages.OfType<SessionScheduled>().Count()).IsEqualTo(3);
            var planned = messages.OfType<SessionScheduled>().Last();
            await Assert.That(planned is { MonitoringEnabled: false, ObfuscationEnabled: true, BlockSuspiciousActions: true, MaxAttempts: null }).IsTrue();
            var preparations = messages.OfType<SessionPreparationRequested>().ToArray();
            await Assert.That(preparations.Length).IsEqualTo(2);
            await Assert.That(preparations.All(item =>
                item is { MonitoringEnabled: false, ObfuscationEnabled: true, BlockSuspiciousActions: true, MaxAttempts: null })).IsTrue();
        });

    [Test]
    public Task ConcurrentRemovalOfGroupsAndIndividualsKeepsAtLeastOneAssignment(CancellationToken ct) =>
        WithSessions(ct, async (store, database) => {
            var teacher = UserId.Create(Guid.NewGuid());
            var request = new NewSession(TestId.Create(Guid.NewGuid()), "Семинар", ["ЭФБО-01-24"], [Guid.NewGuid()],
                new(SessionTimeMode.Manual), new(SessionTimeMode.Manual), 1);
            var id = SessionId.Create(Value(await store.Create(request, teacher, GetTest, ct)).SessionId);
            var outcomes = await Task.WhenAll(
                store.Update(id, teacher, new(null, [], null, null, null), ct),
                store.Update(id, teacher, new(null, null, [], null, null), ct));
            await Assert.That(outcomes.Count(item => item is Err { Kind: ErrKind.Validation })).IsEqualTo(1);
            var result = Value(await store.Find(id, teacher, true, null, ct));
            await Assert.That(result.GroupIds.Length + result.StudentIds.Length).IsEqualTo(1);
            await Assert.That(result.Revision).IsEqualTo(2);
            await using var db = await database.Open(ct);
            await Assert.That(await db.ExecuteScalarAsync<int>("SELECT count(*)::int FROM outbox")).IsEqualTo(3);
        });

    [Test]
    public Task MetricsJoinTheFirstPublicationWithTheFirstGroupAssignmentAcrossVersions(CancellationToken ct) =>
        WithSessions(ct, async (store, database) => {
            var author = UserId.Create(Guid.NewGuid());
            var other = UserId.Create(Guid.NewGuid());
            var first = TestId.Create(Guid.NewGuid());
            var next = TestId.Create(Guid.NewGuid());
            var published = DateTimeOffset.UtcNow.AddMinutes(-10);
            var created = new TestCreated(first, Guid.NewGuid(), DraftTestId.Create(Guid.NewGuid()), author.Value,
                "Первая версия", published, new(), published.AddMinutes(-20), 4, 1);
            var projection = (ISessionProjection)store;
            await using var db = await database.Open(ct);
            await using (var tx = await db.BeginTransactionAsync(ct)) {
                await projection.ApplyCreated(db, tx, created, ct);
                await projection.ApplyCreated(db, tx, created with {
                    TestId = next, PublicationId = Guid.NewGuid(), FirstQuestionCount = null, FirstBankCount = null
                }, ct);
                await tx.CommitAsync(ct);
            }
            var input = new NewSession(next, "Семинар", [], [Guid.NewGuid()],
                new(SessionTimeMode.Manual), new(SessionTimeMode.Manual), 2);
            var id = SessionId.Create(Value(await store.Create(input, author, GetTest, ct)).SessionId);
            _ = Value(await store.Create(input with { GroupIds = ["А"] }, other, GetTest, ct));
            var before = (await store.TestMetrics(author, ct)).Single();
            await Assert.That(before is { BankCount: 1, QuestionCount: 4, Pilot: false, AssignedAt: null }).IsTrue();
            _ = Value(await store.Update(id, author, new(null, ["А"], null, null, null), ct));
            var stamp = (await store.TestMetrics(author, ct)).Single().AssignedAt;
            await Assert.That(stamp > published).IsTrue();
            _ = Value(await store.Update(id, author, new(null, [], null, null, null), ct));
            _ = Value(await store.Create(input with { GroupIds = ["А"] }, author, GetTest, ct));
            await Assert.That(await store.SetTestMetric(other, first.Value, true, 12, ct)).IsFalse();
            await Assert.That(await store.SetTestMetric(author, first.Value, true, 42.5m, ct)).IsTrue();
            var after = (await store.TestMetrics(author, ct)).Single();
            await Assert.That(after.AssignedAt).IsEqualTo(stamp);
            await Assert.That(after.BaselineMinutes).IsEqualTo(42.5m);
            await Assert.That(after.Pilot).IsTrue();
            await Assert.That(await store.TestMetrics(other, ct)).IsEmpty();
            await Assert.That(await store.SetTestMetric(author, first.Value, false, null, ct)).IsTrue();
            await Assert.That((await store.TestMetrics(author, ct)).Single().BaselineMinutes).IsNull();
        });

    private static async Task WithSessions(CancellationToken ct, Func<ISessions, PlatformDatabase, Task> test) {
        var connection = Environment.GetEnvironmentVariable("PLATFORM_TEST_POSTGRES");
        if (string.IsNullOrWhiteSpace(connection)) Skip.Test("Set PLATFORM_TEST_POSTGRES to run with PostgreSQL.");
        var schema = "sessions_test_" + Guid.NewGuid().ToString("N");
        await using var database = new PlatformDatabase(connection!, schema);
        await using var services = new ServiceCollection().AddSingleton(database).AddSingleton(TimeProvider.System)
            .AddDatabase().BuildServiceProvider();
        try {
            await database.Migrate(services.GetServices<Migration>(), ct);
            var store = services.GetRequiredService<ISessions>();
            await test(store, database);
        }
        finally {
            await using var cleanup = new NpgsqlConnection(connection);
            await cleanup.OpenAsync(CancellationToken.None);
            await cleanup.ExecuteAsync($"DROP SCHEMA IF EXISTS {schema} CASCADE");
        }
    }

    private static SessionDetails Value(ErrOr<SessionDetails> result) => result is Ok<SessionDetails> ok
        ? ok.Value : throw new InvalidOperationException($"Expected session, got {result}.");
}