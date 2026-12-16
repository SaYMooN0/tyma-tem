using System.Buffers.Binary;
using System.Security.Cryptography;
using Shared.Domain.Ids;

namespace Shared.Domain.Tests.Rules;

public static class VariantGenerator
{
    public const int CurrentVersion = 1;

    public static VariantSnapshot[] Generate(TestId testId, Guid batchId, int count, TestContent test, int generatorVersion = CurrentVersion) {
        if (count is < 1 or > 100) throw new ArgumentOutOfRangeException(nameof(count));
        if (batchId == Guid.Empty) throw new ArgumentException("Batch ID must be nonempty.", nameof(batchId));
        if (generatorVersion != 1) throw new InvalidOperationException("Unsupported variant generator version.");
        var questions = test.Questions!.ToDictionary(question => question.QuestionId);
        return Enumerable.Range(0, count).Select(index => GenerateVariant(testId, batchId, index, test, questions)).ToArray();
    }

    private static VariantSnapshot GenerateVariant(TestId testId, Guid batch, int index, TestContent test,
        Dictionary<Guid, Question> questions) {
        Span<byte> seed = stackalloc byte[36];
        testId.Value.TryWriteBytes(seed[..16]);
        batch.TryWriteBytes(seed[16..32]);
        BinaryPrimitives.WriteInt32LittleEndian(seed[32..], index);
        var digest = SHA256.HashData(seed);
        var variantId = new Guid(digest.AsSpan(0, 16));
        var random = new StableShuffle(BinaryPrimitives.ReadUInt64LittleEndian(digest.AsSpan(16)));
        var candidates = test.Structure!.Select(slot => random.Order(slot.QuestionIds!, slot.Kind == SlotKind.Random)).ToArray();
        if (!SlotAssignment.TryAssign(candidates, out var selection))
            throw new InvalidOperationException("Published test has no valid question assignment.");
        // Shuffle positions with their overrides, keeping the seeded draw order for old test versions.
        var slots = random.Order(Enumerable.Range(0, selection.Length).ToArray(), test.Settings!.QuestionOrder == AnswerOrder.Random);
        var managed = test.Settings.Navigation == NavigationMode.SharedAndControlled;
        var result = slots.Select(i => Snapshot(questions[selection[i]], test.Structure![i], random, managed)).ToArray();
        return new(variantId, testId, result);
    }

    private static VariantQuestion Snapshot(Question question, QuestionSlot slot, StableShuffle random, bool managed) {
        // Legacy question timers apply only to controlled runs. An explicit zero disables inheritance.
        var duration = slot.QuestionDurationSeconds ?? (managed ? question.QuestionDurationSeconds : null);
        var presentation = AnswerRules.Presentation(question);
        var shuffle = question.AnswerOrder == AnswerOrder.Random;
        return new(question.QuestionId, question.Content ?? "", slot.MaxPoints ?? question.MaxPoints,
            presentation with {
                Choices = random.Order(presentation.Choices, shuffle),
                Items = random.Order(presentation.Items, shuffle),
                Categories = random.Order(presentation.Categories, shuffle)
            }, AnswerRules.EffectiveRule(question), question.ExpectedAnswer, question.Explanation,
            duration is > 0 ? duration : null, question.ContentItems);
    }

    // SplitMix64 fixes generation across runtime releases. The seed includes immutable version, batch and index.
    private sealed class StableShuffle(ulong state)
    {
        public T[] Order<T>(T[] input, bool shuffle) {
            var values = (T[])input.Clone();
            if (!shuffle) return values;
            for (var i = values.Length - 1; i > 0; i--) {
                var j = (int)(Next() % (uint)(i + 1));
                (values[i], values[j]) = (values[j], values[i]);
            }
            return values;
        }

        private ulong Next() {
            state += 0x9E3779B97F4A7C15;
            var value = state;
            value = (value ^ (value >> 30)) * 0xBF58476D1CE4E5B9;
            value = (value ^ (value >> 27)) * 0x94D049BB133111EB;
            return value ^ (value >> 31);
        }
    }
}