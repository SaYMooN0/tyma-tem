using System.Text.Json;
using Shared.Domain.Errors;
using Shared.Domain.Ids;
using Shared.Domain.Serialization;
using Shared.Domain.Tests.Rules;
using Shared.Domain.Tests;
using Shared.Domain.Users;
using Shared.IntegrationEvents;

namespace Platform.Tests;

public sealed class PublicationTests
{
    private static readonly Guid First = Guid.Parse("da27c1cb-a689-4e31-9df5-5148aa8a6c58");
    private static readonly Guid Second = Guid.Parse("3627348d-4c40-47ea-be7d-16daf6faf87b");
    private static readonly Guid Third = Guid.Parse("6d4a3d08-0cc6-4e13-8b7b-8d99a45f7fd8");
    private static readonly TestId Test = TestId.Create(Guid.Parse("55851fab-ed45-4692-bb13-1e1b5b13026c"));
    private static readonly Guid Batch = Guid.Parse("2f448638-f0ce-4a14-9e6d-0404ecb89f42");

    [Test]
    public async Task RandomSlotCannotReuseAQuestionRequiredByAFixedSlot() {
        var test = new TestContent("Distinct questions", Questions: [Question(First)],
            Structure:
            [
                new(Guid.NewGuid(), SlotKind.Fixed, [First]),
                new(Guid.NewGuid(), SlotKind.Random, [First])
            ], Settings: new());

        await Assert.That(PublicationRules.Validate(test).Any(issue => issue.Path == "structure")).IsTrue();
    }

    [Test]
    public async Task GenerationUsesStableBatchIdsAndSelectsDistinctQuestions() {
        var test = new TestContent("Choice bank", Questions: [Question(First), Question(Second), Question(Third)],
            Structure:
            [
                new(Guid.NewGuid(), SlotKind.Random, [First, Second, Third]),
                new(Guid.NewGuid(), SlotKind.Fixed, [First]),
                new(Guid.NewGuid(), SlotKind.Random, [Second, Third])
            ], Settings: new(QuestionOrder: AnswerOrder.Random));

        await Assert.That(PublicationRules.Validate(test)).IsEmpty();
        var one = VariantGenerator.Generate(Test, Batch, 100, test);
        var retry = VariantGenerator.Generate(Test, Batch, 100, test);

        await Assert.That(one.Select(variant => variant.VariantId).Distinct().Count()).IsEqualTo(100);
        await Assert.That(JsonSerializer.Serialize(retry, AppJson.Options)).IsEqualTo(JsonSerializer.Serialize(one, AppJson.Options));
        foreach (var variant in one) await Assert.That(variant.Questions.Select(question => question.QuestionId).Distinct().Count()).IsEqualTo(3);
    }

    [Test]
    public async Task PublishedAnswersMustReferenceVisibleChoices() {
        var question = Question(First) with { ExpectedAnswer = JsonSerializer.SerializeToElement(Guid.NewGuid()) };
        var test = new TestContent("Broken choice", Questions: [question],
            Structure: [new(Guid.NewGuid(), SlotKind.Fixed, [First])], Settings: new());

        await Assert.That(PublicationRules.Validate(test).Any(issue => issue.Path == "questions[0].expectedAnswer" && issue.QuestionId == First)).IsTrue();
    }

    [Test]
    public async Task ContractsKeepEventFieldsAtRoot() {
        var body = new NewUserAdded(First, UserRole.Student, "ЭФБО-01-24");
        var json = EventEnvelope.Write(Second, DateTimeOffset.UnixEpoch, body);
        var parsed = EventEnvelope.Parse(json);
        await Assert.That(parsed.EventId).IsEqualTo(Second);
        await Assert.That(parsed.EventType).IsEqualTo("NewUserAdded");
        await Assert.That((await Assert.That(parsed.Body).IsTypeOf<NewUserAdded>())).IsEqualTo(body);
        using var root = JsonDocument.Parse(json);
        await Assert.That(root.RootElement.GetProperty("role").GetString()).IsEqualTo("Student");
        await Assert.That(root.RootElement.TryGetProperty("occurredAt", out _)).IsTrue();
    }

    [Test]
    public async Task PublicationEventsExposeTypedIdentifiersAsUuidStrings() {
        var draft = DraftTestId.Create(First);
        var body = new TestCreated(Test, Second, draft, Third, "Published", DateTimeOffset.UnixEpoch, new());
        var json = EventEnvelope.Write(Batch, DateTimeOffset.UnixEpoch, body);
        var parsed = (await Assert.That(EventEnvelope.Parse(json).Body).IsTypeOf<TestCreated>())!;

        await Assert.That(parsed.TestId).IsEqualTo(Test);
        await Assert.That(parsed.DraftTestId).IsEqualTo(draft);
        using var document = JsonDocument.Parse(json);
        await Assert.That(document.RootElement.GetProperty("testId").GetGuid()).IsEqualTo(Test.Value);
        await Assert.That(document.RootElement.GetProperty("draftTestId").GetGuid()).IsEqualTo(draft.Value);
    }

    [Test]
    public async Task QuestionScoresAndSlotTimersFollowTheDrawThroughShuffle() {
        var test = new TestContent("Mixed", Questions: [Question(First) with { QuestionDurationSeconds = 120 },
            Question(Second) with { MaxPoints = 4 }, Question(Third) with { MaxPoints = 4 }], Structure: [
                new(Guid.NewGuid(), SlotKind.Fixed, [First], QuestionDurationSeconds: 0),
                new(Guid.NewGuid(), SlotKind.Random, [Second, Third], QuestionDurationSeconds: 25),
                new(Guid.NewGuid(), SlotKind.Random, [Second, Third], QuestionDurationSeconds: 25)
            ], Settings: new(NavigationMode.SharedAndControlled, AnswerOrder.Random));

        await Assert.That(PublicationRules.Check(test).Value).IsTypeOf<Ok>();
        var variants = VariantGenerator.Generate(Test, Batch, 30, test);
        foreach (var variant in variants) {
            await Assert.That(variant.Questions.Select(q => q.QuestionId).Distinct().Count()).IsEqualTo(3);
            await Assert.That(variant.Questions.Single(q => q.QuestionId == First).QuestionDurationSeconds).IsNull();
            await Assert.That(variant.Questions.Where(q => q.QuestionId != First)
                .All(q => q.MaxScore == 4 && q.QuestionDurationSeconds == 25)).IsTrue();
        }
        var invalid = test with { Structure = [new(Guid.NewGuid(), SlotKind.Random, [First, Second], QuestionDurationSeconds: 86401)] };
        var paths = PublicationRules.Validate(invalid).Select(issue => issue.Path).ToArray();
        await Assert.That(paths).Contains("structure[0].questionIds");
        await Assert.That(paths).Contains("structure[0].questionDurationSeconds");
    }

    [Test]
    public async Task ManagedQuestionsCarryIndependentOptionalDurations() {
        var test = new TestContent("Managed", Questions: [Question(First) with { QuestionDurationSeconds = 30 }, Question(Second)],
            Structure: [new(Guid.NewGuid(), SlotKind.Fixed, [First]), new(Guid.NewGuid(), SlotKind.Fixed, [Second])],
            Settings: new(NavigationMode.SharedAndControlled, AttemptDurationSeconds: 0));
        var normalized = PublicationRules.Normalize(test);

        await Assert.That(PublicationRules.Check(normalized).Value).IsTypeOf<Ok>();
        await Assert.That(normalized.Settings!.AttemptDurationSeconds).IsNull();
        var questions = (VariantGenerator.Generate(Test, Batch, 1, normalized).Single()).Questions;
        await Assert.That(questions[0].QuestionDurationSeconds).IsEqualTo(30);
        await Assert.That(questions[1].QuestionDurationSeconds).IsNull();
    }

    [Test]
    [Arguments(0)]
    [Arguments(-1)]
    public async Task ManagedQuestionDurationValidationUsesTheFieldPath(int duration) {
        var test = new TestContent("Managed", Questions: [Question(First) with { QuestionDurationSeconds = duration }],
            Structure: [new(Guid.NewGuid(), SlotKind.Fixed, [First])], Settings: new(NavigationMode.SharedAndControlled));

        var error = (await Assert.That(PublicationRules.Check(test).Value).IsTypeOf<Err>())!;
        await Assert.That(error.Code).IsEqualTo("invalid_publication");
        await Assert.That(error.Details!["questions[0].questionDurationSeconds"]).IsNotEmpty();
    }

    [Test]
    public async Task LegacySoloSettingsRetainTheAttemptDurationAndIgnoreQuestionTimers() {
        var legacy = AppJson.Read<TestContent>("""
            {"name":"Legacy","questions":[{"questionId":"da27c1cb-a689-4e31-9df5-5148aa8a6c58",
              "content":"Question","maxPoints":1,"kind":"FreeInput"}],
              "structure":[{"slotId":"3627348d-4c40-47ea-be7d-16daf6faf87b","kind":"Fixed",
              "questionIds":["da27c1cb-a689-4e31-9df5-5148aa8a6c58"]}],
              "settings":{"navigation":"OnlyForward","attemptDurationSeconds":123}}
            """);

        await Assert.That(PublicationRules.Check(legacy).Value).IsTypeOf<Ok>();
        await Assert.That(PublicationRules.Normalize(legacy).Settings!.AttemptDurationSeconds).IsEqualTo(123);
        await Assert.That((legacy.Questions!).Single().QuestionDurationSeconds).IsNull();

        var savedQuestion = (legacy.Questions!).Single() with { QuestionDurationSeconds = 5 };
        var variant = (VariantGenerator.Generate(Test, Batch, 1, legacy with { Questions = [savedQuestion] }).Single());
        await Assert.That((variant.Questions).Single().QuestionDurationSeconds).IsNull();

        var noSoloDuration = legacy with { Settings = legacy.Settings! with { AttemptDurationSeconds = null } };
        await Assert.That(PublicationRules.Check(noSoloDuration).Value).IsTypeOf<Ok>();
        foreach (var seconds in new[] { -1, 0, 86401 }) {
            var invalid = legacy with { Settings = legacy.Settings! with { AttemptDurationSeconds = seconds } };
            await Assert.That(PublicationRules.Validate(invalid).Any(issue => issue.Path == "settings.attemptDurationSeconds")).IsTrue();
        }
    }

    [Test]
    public async Task PublicationRejectsASnapshotTooLargeToTransportAndGradeReliably() {
        var large = Enumerable.Range(0, 100).Select(_ => Question(Guid.NewGuid()) with {
            Content = new string('я', 8000),
            Explanation = new string('я', 8000)
        }).ToArray();
        var test = new TestContent("Oversized questions", Questions: large,
            Structure: large.Select(question => new QuestionSlot(Guid.NewGuid(), SlotKind.Fixed, [question.QuestionId])).ToArray(),
            Settings: new());

        await Assert.That(PublicationRules.Validate(test).Any(issue => issue.Path == "content")).IsTrue();
    }

    [Test]
    public async Task CategoryFilterMustIncludeExactlyTheMatchingQuestions() {
        var slot = new QuestionSlot(Guid.NewGuid(), SlotKind.Random, [First, Second], Filter: new(5, "SQL"));
        var test = new TestContent("Filter", Questions: [
            Question(First) with { Category = "SQL", MaxPoints = 5 },
            Question(Second) with { Category = "SQL", MaxPoints = 5 },
            Question(Third) with { Category = "JS", MaxPoints = 5 }
        ], Structure: [slot], Settings: new());
        await Assert.That(PublicationRules.Check(test).Value).IsTypeOf<Ok>();
        foreach (var ids in new Guid[][] { [First], [First, Second, Third] }) {
            var wrong = test with { Structure = [slot with { QuestionIds = ids }] };
            await Assert.That(PublicationRules.Validate(wrong).Any(issue => issue.Path == "structure[0].questionIds")).IsTrue();
        }
    }

    [Test]
    public async Task LegacySlotScoreCannotChangeTheQuestionScore() {
        var slot = new QuestionSlot(Guid.NewGuid(), SlotKind.Fixed, [First]);
        var json = AppJson.Write(slot).Replace("{", "{\"maxPoints\":99,");
        var test = new TestContent("Score", Questions: [Question(First)],
            Structure: [AppJson.Read<QuestionSlot>(json)], Settings: new());
        await Assert.That(VariantGenerator.Generate(Test, Batch, 1, test)[0].Questions[0].MaxScore).IsEqualTo(1m);
    }

    private static Question Question(Guid id) {
        var correct = Guid.NewGuid();
        return new(id, "Which option?", 1, QuestionType.SingleChoice,
            Choices: [new(correct, "Yes"), new(Guid.NewGuid(), "No")],
            ExpectedAnswer: JsonSerializer.SerializeToElement(correct), AnswerOrder: AnswerOrder.Random);
    }
}