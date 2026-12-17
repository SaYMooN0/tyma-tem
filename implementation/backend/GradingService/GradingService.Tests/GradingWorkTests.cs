using GradingService.Core;
using Shared.Domain.Errors;
using Shared.Domain.Ids;
using Shared.Domain.Tests;
using Shared.IntegrationEvents;

namespace GradingService.Tests;

public sealed class GradingWorkTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);

    [Test]
    public async Task FullManualReviewPublishesVersionOneAndRetryKeepsIt() {
        var question = QuestionScoringTests.Create(QuestionType.FreeInput, GradingMode.Manual, "answer");
        var work = Create(question);
        await Assert.That(work.Grade).IsNull();
        var grades = new[] { new ManualGrade(question.QuestionId, 4m) };

        var updated = Reviewed(work.Apply(grades, work.Revision, Now));
        await Assert.That(updated.Grade?.Score).IsEqualTo(4m);
        await Assert.That(updated.Grade?.Version).IsEqualTo(1);

        var repeated = Reviewed(updated.Apply(grades, work.Revision, Now.AddMinutes(1)));
        await Assert.That(repeated).IsSameReferenceAs(updated);
    }

    [Test]
    public async Task FixingPublishedGradeIncrementsTheVersion() {
        var question = QuestionScoringTests.Create(QuestionType.FreeInput, GradingMode.Manual, "answer");
        var work = Create(question);
        var questionId = question.QuestionId;

        var first = Reviewed(work.Apply([new(questionId, 4m)], work.Revision, Now));
        var corrected = Reviewed(first.Apply([new(questionId, 5m)], first.Revision, Now.AddMinutes(1)));

        await Assert.That(corrected.Grade?.Version).IsEqualTo(2);
        await Assert.That(corrected.Grade?.Score).IsEqualTo(5m);
    }

    [Test]
    public async Task AnOutOfRangeScoreDoesNotChangeTheWork() {
        var question = QuestionScoringTests.Create(QuestionType.FreeInput, GradingMode.Manual, "answer");
        var work = Create(question);

        await Assert.That(work.Apply([new(question.QuestionId, 7m)], work.Revision, Now) is Err { Code: "invalid_question_grades" }).IsTrue();
        await Assert.That(work.Grade).IsNull();
        await Assert.That((work.Points).Single()).IsNull();
    }

    private static GradingWork Create(SubmittedQuestion question) =>
        GradingWork.Create(GradingSubmission.FromEvent(new AttemptFinished(
            Guid.NewGuid(), Guid.NewGuid(), TestId.Create(Guid.NewGuid()), Guid.NewGuid(), Guid.NewGuid(), 1,
            Now.AddMinutes(-1), Now, SubmissionReason.Manual, [question])), Now);

    private static GradingWork Reviewed(ErrOr<GradingWork> result) =>
        result is Ok<GradingWork> reviewed ? reviewed.Value : throw new InvalidOperationException("Expected successful review.");
}