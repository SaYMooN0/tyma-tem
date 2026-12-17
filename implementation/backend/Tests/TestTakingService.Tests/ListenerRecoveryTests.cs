using Microsoft.Extensions.Logging.Abstractions;
using Shared.Domain.Ids;
using Shared.Domain.Tests;
using TestTakingService.Application;
using TestTakingService.Core;

namespace Platform.Tests;

public sealed partial class RuntimePostgresTests
{
    [Test]
    public async Task ListenStartupCatchesMissedTransitionForExistingStreams(CancellationToken ct) {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("PLATFORM_TEST_POSTGRES")))
            Skip.Test("Set PLATFORM_TEST_POSTGRES to run with PostgreSQL.");
        await using var scenario = await Scenario.Create(navigation: NavigationMode.SharedAndControlled, timedPair: true);
        var teacher = UserId.Create(scenario.Teacher);
        var student = UserId.Create(scenario.Students[0]);
        var runtime = scenario.Runtime;
        var ready = Value(await runtime.ChangeRun(scenario.Session, teacher, new(RunAction.Start), ct));
        _ = Value(await runtime.Admit(student, ready.Run!.JoinCode, scenario.Session, ct));
        _ = Value(await runtime.ChangeRun(scenario.Session, teacher, new(RunAction.Question, Position: 0), ct));
        var attempt = Value(await runtime.Start(scenario.Session, student, null, ct, Delivery.Preload));

        // Keep both SSE subscriptions alive while PostgreSQL is not listening. The last transition
        // is already committed before LISTEN, so no notification or heartbeat can rescue this test.
        using var listener = new RuntimeEventStream(scenario.Db, runtime, NullLogger<RuntimeEventStream>.Instance);
        using var first = listener.Subscribe(scenario.Session, teacher: false, preload: true);
        using var second = listener.Subscribe(scenario.Session, teacher: false, preload: true);
        var latest = Value(await runtime.ChangeRun(scenario.Session, teacher, new(RunAction.Question, Position: 1), ct));
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        await listener.StartAsync(ct);
        try {
            var signal = await first.Stream.Reader.ReadAsync(timeout.Token);
            var duplicate = await second.Stream.Reader.ReadAsync(timeout.Token);
            await Assert.That(signal.Version).IsEqualTo(latest.StateVersion);
            await Assert.That(signal.Delivery).IsNotNull();
            await Assert.That(ReferenceEquals(signal.Delivery, duplicate.Delivery)).IsTrue();
            var delivery = await signal.Delivery!.Value.WaitAsync(timeout.Token);
            var key = delivery!.Keys[student.Value];
            await Assert.That(Decrypt(attempt.Preload![1], key).Position).IsEqualTo(1);
            await Assert.That(delivery.Keys.Count).IsEqualTo(1);
        }
        finally {
            await listener.StopAsync(ct);
        }
    }
}
