using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Dapper;
using Microsoft.Extensions.Caching.Memory;
using Shared.Domain.Serialization;
using Shared.Domain.Tests;
using TestTakingService.Core;

namespace TestTakingService.Database;

internal sealed partial class PostgresRuntime : IDisposable
{
    private readonly MemoryCache cache = new(new MemoryCacheOptions { SizeLimit = 32 * 1024 * 1024 });
    public void Dispose() => cache.Dispose();

    // Authorization is never cached. Every key lookup follows a fresh attempt or broadcast check.
    private byte[][] QuestionKeys(AttemptRow attempt, int count) {
        var scope = (attempt.StudentId, attempt.SessionId, attempt.RunId, attempt.AttemptId);
        if (cache.TryGetValue(scope, out byte[][]? keys) && keys is not null) return keys;
        var prefix = $"test-taking:v1:{attempt.StudentId}:{attempt.SessionId}:{attempt.RunId}:{attempt.AttemptId}:";
        keys = new byte[count][];
        for (var i = 0; i < keys.Length; i++)
            keys[i] = HMACSHA256.HashData(attempt.PreloadSecret, Encoding.UTF8.GetBytes(prefix + i));
        cache.Set((attempt.StudentId, attempt.AttemptId), attempt.SessionId,
            new MemoryCacheEntryOptions().SetSize(320).SetSlidingExpiration(TimeSpan.FromMinutes(10)));
        return cache.Set(scope, keys, new MemoryCacheEntryOptions().SetSize(512 + 72L * count)
            .SetSlidingExpiration(TimeSpan.FromMinutes(10)));
    }

    private static byte[] Encrypt(QuestionView question, Guid attempt, byte[] key) {
        var plaintext = JsonSerializer.SerializeToUtf8Bytes(question, AppJson.Options);
        // Browser AES-GCM expects the tag appended to ciphertext. Prefix each packet with its random IV.
        var packet = new byte[12 + plaintext.Length + 16];
        var iv = packet.AsSpan(0, 12);
        RandomNumberGenerator.Fill(iv);
        using var aes = new AesGcm(key, 16);
        aes.Encrypt(iv, plaintext, packet.AsSpan(12, plaintext.Length), packet.AsSpan(12 + plaintext.Length),
            Encoding.UTF8.GetBytes($"{attempt}:{question.Position}"));
        return packet;
    }

    private AttemptView Protect(AttemptView view, AttemptRow stored, VariantSnapshot variant, Delivery delivery) {
        if (delivery == Delivery.Plain || view.FinishedAt.HasValue || view.Navigation == NavigationMode.FreeNavigation ||
            view.Questions.Length != 1) return view;
        var current = view.Questions[0];
        var keys = QuestionKeys(stored, variant.Questions.Length);
        var unlock = new QuestionUnlock(view.AttemptId, current.Position, keys[current.Position], current.Answer,
            current.ExpectedAnswer, current.Explanation);
        byte[][]? packets = null;
        if (delivery == Delivery.Preload) {
            packets = new byte[keys.Length][];
            for (var i = 0; i < keys.Length; i++) {
                // Never serialize the variant, an answer, a reference, a grading rule or an explanation.
                var safe = ViewQuestion(variant.Questions[i], i, null, false);
                packets[i] = Encrypt(view.ObfuscationEnabled ? QuestionObfuscation.Encode(safe) : safe, view.AttemptId, keys[i]);
            }
        }
        return view with { Questions = [], Preload = packets, Unlock = unlock };
    }

    // One batch per committed session version. The final query checks the version again so
    // a concurrent transition or roster change cannot pair stale permissions with a new run.
    public async Task<QuestionBroadcast?> Broadcast(Guid session, long version, CancellationToken ct) {
        await using var db = await store.Open(ct);
        var row = await ReadRuntime(db, null, session, RuntimeLock.None, ct);
        if (row is null || row.StateVersion != version ||
            row.ReadSettings() is not { Navigation: NavigationMode.SharedAndControlled } settings ||
            row.ReadRun() is not { Position: >= 0 } run) return null;
        CacheRun(row, run);
        var current = run.Variant.Questions[run.Position];
        var attempts = await db.QueryAsync<AttemptRow>(new CommandDefinition("""
            SELECT a.attempt_id, a.student_id, a.session_id, a.run_id, a.preload_secret,
                   (a.answers->@Question)::text AS current_answer
            FROM attempts a
            JOIN session_runtime r USING(session_id)
            JOIN participants p USING(session_id,student_id)
            JOIN run_admissions ad USING(run_id,student_id)
            WHERE a.session_id=@Session AND a.run_id=@Run AND r.state_version=@Version
              AND a.finished_at IS NULL AND p.eligible
            """, new { Session = session, Run = run.RunId, Version = version, Question = current.QuestionId.ToString() },
            cancellationToken: ct));
        var now = time.GetUtcNow();
        var status = row.Status(now, settings, run);
        if (status is not (RuntimeStatus.Running or RuntimeStatus.Paused)) return null;
        var reference = RuntimeRules.ShowReference(settings.EffectiveCorrectAnswersVisibility, now, null,
            false, run.Revealed.Contains(run.Position));
        var runView = ViewRun(run, true, status == RuntimeStatus.Running, now, null, true)!;
        var keys = attempts.ToDictionary(a => a.StudentId, a => new QuestionUnlock(a.AttemptId, run.Position,
            QuestionKeys(a, run.Variant.Questions.Length)[run.Position],
            a.CurrentAnswer is null ? null : AppJson.Read<JsonElement>(a.CurrentAnswer),
            reference ? current.ExpectedAnswer : null, reference ? current.Explanation : null));
        return new(runView, now, keys);
    }
}
