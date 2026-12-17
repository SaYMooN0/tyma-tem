using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Dapper;
using Shared.Domain.Ids;
using Shared.Domain.Serialization;
using Shared.Domain.Tests;
using TestTakingService.Core;
using TestTakingService.Database;

namespace Platform.Tests;

public sealed partial class RuntimePostgresTests
{
    private static QuestionView Decrypt(byte[] packet, QuestionUnlock current) {
        var message = new byte[packet.Length - 28];
        using var aes = new AesGcm(current.Key, 16);
        aes.Decrypt(packet.AsSpan(0, 12), packet.AsSpan(12, message.Length), packet.AsSpan(packet.Length - 16), message,
            Encoding.UTF8.GetBytes($"{current.AttemptId}:{current.Position}"));
        var json = Encoding.UTF8.GetString(message);
        using var document = JsonDocument.Parse(json);
        foreach (var field in new[] { "expectedAnswer", "explanation", "gradingRule" })
            if (document.RootElement.TryGetProperty(field, out _)) throw new InvalidDataException(field);
        return AppJson.Read<QuestionView>(json);
    }

    private static bool Rejected(byte[] packet, QuestionUnlock current) {
        try { Decrypt(packet, current); }
        catch (AuthenticationTagMismatchException) { return true; }
        return false;
    }

    [Test]
    public async Task ForwardKeysRecoverAfterCacheLossAndCannotUnlockAnotherPositionOrAttempt(CancellationToken ct) {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("PLATFORM_TEST_POSTGRES")))
            Skip.Test("Set PLATFORM_TEST_POSTGRES to run with PostgreSQL.");
        await using var scenario = await Scenario.Create(navigation: NavigationMode.OnlyForward, timedPair: true);
        var student = UserId.Create(scenario.Students[0]);
        var old = Value(await scenario.Runtime.Start(scenario.Session, student, "one", ct, Delivery.Preload));
        var id = AttemptId.Create(old.AttemptId);
        await Assert.That(old.Questions.Length).IsEqualTo(0);
        await Assert.That(old.Preload!.Length).IsEqualTo(2);
        await Assert.That(Decrypt(old.Preload[0], old.Unlock!).QuestionId).IsEqualTo(scenario.Question);
        await Assert.That(Rejected(old.Preload[1], old.Unlock! with { Position = 1 })).IsTrue();
        await Assert.That(old.Unlock.ExpectedAnswer).IsNull();
        await Assert.That(Failure(await scenario.Runtime.GetReview(id, UserId.Create(scenario.Students[1]), ct, Delivery.Preload)))
            .IsEqualTo(RuntimeErrors.NotFound);
        var answer = JsonSerializer.SerializeToElement(scenario.GoodAnswer);
        _ = Value(await scenario.Runtime.Save(id, scenario.Question, student, answer, ct));
        var restored = Value(await scenario.Runtime.GetReview(id, student, ct, Delivery.Key));
        await Assert.That(restored.Unlock!.Answer!.Value.GetGuid()).IsEqualTo(scenario.GoodAnswer);
        await Assert.That(restored.Preload).IsNull();
        await Assert.That(Failure(await scenario.Runtime.Move(id, student, 2, ct, Delivery.Key)))
            .IsEqualTo(RuntimeErrors.InvalidPosition);
        using var restarted = scenario.FreshRuntime();
        var next = Value(await restarted.Move(id, student, 1, ct, Delivery.Key));
        await Assert.That(next.Preload).IsNull();
        await Assert.That(next.Unlock!.Position).IsEqualTo(1);
        await Assert.That(Decrypt(old.Preload[1], next.Unlock).Position).IsEqualTo(1);
        await Assert.That(Failure(await restarted.Move(id, student, 0, ct, Delivery.Key)))
            .IsEqualTo(RuntimeErrors.InvalidPosition);
        _ = Value(await restarted.Submit(id, student, ct));
        var done = Value(await restarted.GetReview(id, student, ct, Delivery.Preload));
        await Assert.That(done.Preload).IsNull();
        await Assert.That(done.Unlock).IsNull();
        var retry = Value(await restarted.Start(scenario.Session, student, "two", ct, Delivery.Preload));
        await Assert.That(Rejected(retry.Preload![0], retry.Unlock! with { Key = old.Unlock.Key })).IsTrue();
    }

    [Test]
    public async Task BroadcastOnlyUnlocksTheAuthorizedVersionAndEligibleActiveAttempts(CancellationToken ct) {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("PLATFORM_TEST_POSTGRES")))
            Skip.Test("Set PLATFORM_TEST_POSTGRES to run with PostgreSQL.");
        await using var scenario = await Scenario.Create(navigation: NavigationMode.SharedAndControlled, timedPair: true);
        var teacher = UserId.Create(scenario.Teacher);
        var student = UserId.Create(scenario.Students[0]);
        var other = UserId.Create(scenario.Students[1]);
        var runtime = scenario.Runtime;
        var ready = Value(await runtime.ChangeRun(scenario.Session, teacher, new(RunAction.Start), ct));
        await Assert.That(await runtime.Broadcast(scenario.Session, ready.StateVersion, ct)).IsNull();
        foreach (var learner in new[] { student, other })
            _ = Value(await runtime.Admit(learner, ready.Run!.JoinCode, scenario.Session, ct));
        var first = Value(await runtime.ChangeRun(scenario.Session, teacher, new(RunAction.Question, Position: 0), ct));
        var a = Value(await runtime.Start(scenario.Session, student, null, ct, Delivery.Preload));
        var b = Value(await runtime.Start(scenario.Session, other, null, ct, Delivery.Preload));
        await Assert.That(Rejected(a.Preload![0], a.Unlock! with { Key = b.Unlock!.Key })).IsTrue();
        await Assert.That(Failure(await runtime.Move(AttemptId.Create(a.AttemptId), student, 1, ct, Delivery.Key)))
            .IsEqualTo(RuntimeErrors.InvalidPosition);
        _ = Value(await runtime.Submit(AttemptId.Create(b.AttemptId), other, ct));
        var second = Value(await runtime.ChangeRun(scenario.Session, teacher, new(RunAction.Question, Position: 1), ct));
        using var restarted = scenario.FreshRuntime();
        await Assert.That(await restarted.Broadcast(scenario.Session, first.StateVersion, ct)).IsNull();
        var frame = (await restarted.Broadcast(scenario.Session, second.StateVersion, ct))!;
        await Assert.That(frame.Run.Question).IsNull();
        await Assert.That(frame.Keys.Keys.Single()).IsEqualTo(student.Value);
        var unlock = frame.Keys[student.Value];
        await Assert.That(unlock.ExpectedAnswer).IsNull();
        await Assert.That(Decrypt(a.Preload[1], unlock).Position).IsEqualTo(1);
        var revealed = Value(await runtime.ChangeRun(scenario.Session, teacher, new(RunAction.Reveal), ct));
        var now = (await restarted.Broadcast(scenario.Session, revealed.StateVersion, ct))!;
        await Assert.That(now.Keys[student.Value].ExpectedAnswer!.Value.GetGuid()).IsEqualTo(scenario.GoodAnswer);
        await using var db = await scenario.Db.Open(ct);
        await db.ExecuteAsync("UPDATE participants SET eligible=false WHERE student_id=@Student", new { Student = student.Value });
        var removed = await restarted.Broadcast(scenario.Session, revealed.StateVersion, ct);
        await Assert.That(removed?.Keys.Count ?? 0).IsEqualTo(0);
        await Assert.That(Failure(await restarted.GetReview(AttemptId.Create(a.AttemptId), student, ct, Delivery.Preload)))
            .IsEqualTo(RuntimeErrors.AdmissionRequired);
    }
}
