using Dapper;
using Microsoft.Extensions.DependencyInjection;
using MonitoringService.Core;
using MonitoringService.Database;
using Npgsql;
using Shared.Domain.Errors;
using Shared.Domain.Ids;
using Shared.Domain.Serialization;
using Shared.Infrastructure.Postgres;

namespace MonitoringService.Tests;

public sealed class PresenceTests
{
    [Test]
    [Arguments("""{"type":"page_hidden","visibilityState":"hidden"}""")]
    [Arguments("""{"type":"page_visible","visibilityState":"visible","durationMs":123}""")]
    [Arguments("""{"type":"window_blurred","focused":false}""")]
    [Arguments("""{"type":"window_focused","focused":true,"durationMs":1}""")]
    [Arguments("""{"type":"text_selected","region":"test","characterCount":1}""")]
    [Arguments("""{"type":"text_copied","region":"other","characterCount":0}""")]
    [Arguments("""{"type":"text_cut","region":"test","characterCount":2}""")]
    [Arguments("""{"type":"text_pasted","region":"test","characterCount":2,"text":"😀"}""")]
    [Arguments("""{"type":"context_menu_opened","region":"test"}""")]
    [Arguments("""{"type":"page_reloaded","navigationType":"reload"}""")]
    [Arguments("""{"type":"screenshot_suspected","method":"shortcut","shortcut":"PrintScreen"}""")]
    [Arguments("""{"type":"devtools_suspected","method":"shortcut","reason":"F12"}""")]
    [Arguments("""{"type":"devtools_suspected","method":"geometry","reason":"width_gap"}""")]
    public async Task TypedSignalRoundTrip(string json) {
        var input = AppJson.Read<SignalInput>(json);
        var signal = Value(MonitoringSignal.Parse(input));
        await Assert.That(AppJson.Read<SignalInput>(AppJson.Write(signal))).IsEqualTo(input);
        await Assert.That(MonitoringSignal.Parse(input with { Visible = false }) is Err).IsTrue();
    }

    [Test]
    public async Task TransferMergesDifferentPagesButPreservesAwayAndUnknownGaps() {
        var start = DateTimeOffset.UnixEpoch;
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var result = Presence.Calculate([
            new(a, 1, true, true, start.UtcDateTime),
            new(a, 2, false, false, start.AddSeconds(1).UtcDateTime),
            new(b, 1, true, true, start.AddMilliseconds(1350).UtcDateTime),
            new(b, 2, false, false, start.AddSeconds(3).UtcDateTime),
            new(b, 3, true, true, start.AddMilliseconds(3100).UtcDateTime)
        ], start, null, start.AddSeconds(22));
        await Assert.That(result.AwayMs).IsEqualTo(100L);
        await Assert.That(result.UnknownMs).IsEqualTo(2900L);
        await Assert.That(result.Intervals.Last().Open).IsTrue();
        await Assert.That(result.Intervals.Length).IsEqualTo(2);
    }

    [Test]
    public async Task DeliveryIsAtomicDeduplicatedAndBoundToTheAttempt(CancellationToken ct) {
        var connection = Environment.GetEnvironmentVariable("PLATFORM_TEST_POSTGRES");
        if (string.IsNullOrWhiteSpace(connection)) Skip.Test("Set PLATFORM_TEST_POSTGRES to run with PostgreSQL.");
        var schema = "signals_" + Guid.NewGuid().ToString("N");
        await using var database = new PlatformDatabase(connection!, schema);
        await using var services = new ServiceCollection().AddSingleton(database).AddSingleton(TimeProvider.System)
            .AddDatabase().BuildServiceProvider();

        try {
            await database.Migrate(services.GetServices<Migration>(), ct);
            var store = services.GetRequiredService<IMonitoringRepository>();
            var projection = services.GetRequiredService<IMonitoringProjection>();
            var teacher = UserId.Create(Guid.NewGuid());
            var scope = Value(AttemptScope.Parse(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()));
            var start = DateTimeOffset.UnixEpoch.AddDays(20000);
            var page = Guid.NewGuid();
            var sample = new PresenceSample(page, 1, true, true);
            await using var oldDb = await database.Open(ct);
            await oldDb.ExecuteAsync(new CommandDefinition("""
                INSERT INTO monitored_attempts(attempt_id,session_id,student_id)
                VALUES(@Attempt,@Session,@Student)
                """, new { Attempt = scope.AttemptId.Value, Session = scope.SessionId.Value, Student = scope.StudentId.Value },
                cancellationToken: ct));
            await Assert.That(Value(await store.Sample(scope, sample, start, start, ct))).IsEqualTo(start);
            await Assert.That(Value(await store.Sample(scope, sample, start, start.AddSeconds(5), ct))).IsEqualTo(start);
            await Assert.That(await oldDb.ExecuteScalarAsync<int>("SELECT count(*)::int FROM monitored_attempts WHERE started_at IS NULL")).IsEqualTo(0);
            await oldDb.ExecuteAsync("UPDATE monitored_attempts SET started_at=NULL");
            var paste = Value(MonitoringSignal.Parse(new("text_pasted", Region: "test", CharacterCount: 6, Text: "строка")));
            var question = Guid.NewGuid();
            BrowserEvent Signal(Guid id, long index, int delta) =>
                Value(BrowserEvent.Parse(id, page, index, start.AddSeconds(delta), question, paste));
            var first = Signal(Guid.NewGuid(), 1, 1);
            var now = start.AddSeconds(10);
            var replies = await Task.WhenAll(store.Append(scope, [first], start, now, ct),
                store.Append(scope, [first, first], start, now, ct));
            await Assert.That(await oldDb.ExecuteScalarAsync<int>("SELECT count(*)::int FROM monitored_attempts WHERE started_at IS NULL")).IsEqualTo(0);
            foreach (var reply in replies) await Assert.That(Value(reply).Single()).IsEqualTo(first.EventId);
            await Assert.That(await store.Append(scope, [Signal(first.EventId, 2, 1)], start, now, ct) is Err).IsTrue();
            await Assert.That(await store.Append(scope, [Signal(Guid.NewGuid(), 1, 2)], start, now, ct) is Err).IsTrue();
            await Assert.That(await store.Append(scope, [Signal(Guid.NewGuid(), 2, 11)], start, now, ct) is Err).IsTrue();
            await Assert.That(await store.Append(scope, [Signal(Guid.NewGuid(), 2, -1)], start, now, ct) is Err).IsTrue();

            await using var db = await database.Open(ct);
            await using var tx = await db.BeginTransactionAsync(ct);
            await projection.UpdateSessionAccess(scope.SessionId, teacher, 2, tx, ct);
            await projection.UpdateSessionAccess(scope.SessionId, UserId.Create(Guid.NewGuid()), 1, tx, ct);
            await Assert.That(await projection.SetAttemptFinished(scope, start, now, now.AddSeconds(5), tx, ct) is Ok).IsTrue();
            await tx.CommitAsync(ct);
            await Assert.That(await store.Sample(scope, sample with { Sequence = 2 }, start, now, ct) is Err).IsTrue();
            var late = Signal(Guid.NewGuid(), 2, 11);
            var buffered = Signal(Guid.NewGuid(), 2, 8);
            await Assert.That(await store.Append(scope, [buffered, late], start, now.AddSeconds(2), ct) is Err).IsTrue();
            await Assert.That(Value(await store.Append(scope, [buffered], start, now.AddSeconds(2), ct)).Single()).IsEqualTo(buffered.EventId);
            await store.GatherDue(now.AddSeconds(6), ct);
            await store.GatherDue(now.AddSeconds(7), ct);
            await Assert.That(Value(await store.Append(scope, [first], start, now.AddSeconds(8), ct)).Single()).IsEqualTo(first.EventId);
            await Assert.That(await store.GetAttempt(scope.AttemptId, scope.StudentId, 0, 100, ct) is Err).IsTrue();
            await Assert.That(await store.GetSession(scope.SessionId, scope.StudentId, 0, 100, ct) is Err).IsTrue();
            var log = Value(await store.GetAttempt(scope.AttemptId, teacher, 0, 100, ct));
            await Assert.That(log.Summary.EventCount).IsEqualTo(2);
            await Assert.That(log.Signals.Items.First().Event).IsEqualTo(first);
            await Assert.That(log.Presence.DurationMs).IsEqualTo(10_000L);
            await Assert.That(log.Presence.UnknownMs).IsEqualTo(0L);
            await Assert.That(await db.ExecuteScalarAsync<int>("SELECT count(*)::int FROM outbox")).IsEqualTo(1);
        }
        finally {
            await using var cleanup = new NpgsqlConnection(connection);
            await cleanup.OpenAsync(CancellationToken.None);
            await cleanup.ExecuteAsync($"DROP SCHEMA IF EXISTS {schema} CASCADE");
        }
    }

    private static T Value<T>(ErrOr<T> result) =>
        result is Ok<T> ok ? ok.Value : throw new InvalidOperationException($"Unexpected error {result}");
}