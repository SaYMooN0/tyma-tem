using System.Text.Json;
using Shared.Domain.Tests.Rules;
using Shared.Domain.Tests;

namespace GradingService.Tests;

public sealed class QuestionScoringTests
{
    private static readonly Guid A = Guid.NewGuid();
    private static readonly Guid B = Guid.NewGuid();
    private static readonly Guid C = Guid.NewGuid();
    private static readonly Guid D = Guid.NewGuid();

    [Test]
    public async Task MissingManualAnswerScoresZero() {
        var question = Create(QuestionType.FreeInput, GradingMode.Manual, null);
        await Assert.That(QuestionScoring.InitialScore(question)).IsEqualTo(0m);
    }

    [Test]
    public async Task SubmittedManualAnswerNeedsTeacher() {
        var question = Create(QuestionType.FreeInput, GradingMode.Manual, "answer");
        await Assert.That(QuestionScoring.InitialScore(question)).IsNull();
    }

    [Test]
    public async Task SingleChoiceComparesChoiceIdentifiers() {
        await Assert.That(QuestionScoring.InitialScore(Create(QuestionType.SingleChoice, GradingMode.Exact, A, A))).IsEqualTo(6m);
        await Assert.That(QuestionScoring.InitialScore(Create(QuestionType.SingleChoice, GradingMode.Exact, B, A))).IsEqualTo(0m);
    }

    [Test]
    public async Task ProportionalMultipleChoicePenalizesExtraOptions() {
        var question = Create(QuestionType.MultipleChoice, GradingMode.Proportional, new[] { C, A, D }, new[] { A, C });
        await Assert.That(QuestionScoring.InitialScore(question)).IsEqualTo(3m);
    }

    [Test]
    public async Task FullOrZeroMultipleChoiceIgnoresOrder() {
        var question = Create(QuestionType.MultipleChoice, GradingMode.FullOrZero, new[] { C, B }, new[] { B, C });
        await Assert.That(QuestionScoring.InitialScore(question)).IsEqualTo(6m);
    }

    [Test]
    public async Task OrderingRequiresTheSameSequence() {
        var question = Create(QuestionType.Ordering, GradingMode.Exact, new[] { C, B }, new[] { B, C });
        await Assert.That(QuestionScoring.InitialScore(question)).IsEqualTo(0m);
    }

    [Test]
    [Arguments(QuestionType.Matching)]
    [Arguments(QuestionType.Classification)]
    public async Task AssignmentScoringDoesNotDependOnObjectPropertyOrder(QuestionType type) {
        var question = Create(type, GradingMode.Exact,
            new Dictionary<Guid, Guid> { [A] = C, [B] = D },
            new Dictionary<Guid, Guid> { [B] = D, [A] = C });
        await Assert.That(QuestionScoring.InitialScore(question)).IsEqualTo(6m);
    }

    [Test]
    [Arguments("Кот", 6)]
    [Arguments("Собака", 0)]
    public async Task RegexUsesThePublishedPattern(string answer, int expected) {
        var question = Create(QuestionType.FreeInput, GradingMode.Regex, answer, pattern: "^Кот$");
        await Assert.That(QuestionScoring.InitialScore(question)).IsEqualTo((decimal)expected);
    }

    internal static SubmittedQuestion Create(
        QuestionType type, GradingMode mode, object? answer, object? key = null, string? pattern = null) =>
        new(Guid.NewGuid(), "Вопрос", 6m, new VariantAnswerPresentation(type, [], [], []),
            answer is null ? null : JsonSerializer.SerializeToElement(answer),
            new QuestionGradingRule(mode, pattern), key is null ? null : JsonSerializer.SerializeToElement(key), null);
}