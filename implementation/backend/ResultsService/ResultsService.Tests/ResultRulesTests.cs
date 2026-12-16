using ResultsService.Core;
using Shared.Domain.Ids;
using Shared.Domain.Tests;

namespace ResultsService.Tests;

public sealed class ResultRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);

    [Test]
    public async Task BestAttemptUsesRatioAndNotRawPoints() {
        var highRaw = Attempt(1, 50m, 100m);
        var highRatio = Attempt(2, 8m, 10m);
        await Assert.That(ResultRules.Select([highRaw, highRatio], null)?.Id).IsEqualTo(highRatio.Id);
    }

    [Test]
    public async Task TeacherSelectionPersistsWhenAnotherAttemptGetsABetterGrade() {
        var teacherChoice = Attempt(1, 2m, 10m);
        var other = Attempt(2, 10m, 10m);
        await Assert.That(ResultRules.Select([teacherChoice, other], teacherChoice.Id)?.Id).IsEqualTo(teacherChoice.Id);
    }

    [Test]
    public async Task GradeArrivingBeforeSubmissionDoesNotSatisfyFinalCount() {
        var pendingSubmission = Attempt(1, 5m, 10m) with { FinishedAt = null };
        await Assert.That(ResultRules.IsFinalized(1, [pendingSubmission])).IsFalse();
        await Assert.That(ResultRules.IsFinalized(1, [pendingSubmission with { FinishedAt = Now }])).IsTrue();
    }

    [Test]
    public async Task ResultWithNoReceivedVisibilityIsHidden() {
        await Assert.That(ResultRules.CanShowGrades(null, Now)).IsFalse();
    }

    [Test]
    public async Task DelayedVisibilityIncludesTheSpecifiedInstant() {
        var visibility = new ResultVisibility(ResultVisibilityMode.VisibleAfterDate, Now);
        await Assert.That(ResultRules.CanShowGrades(visibility, Now.AddTicks(-1))).IsFalse();
        await Assert.That(ResultRules.CanShowGrades(visibility, Now)).IsTrue();
    }

    private static ResultAttempt Attempt(int order, decimal score, decimal maxScore) =>
        new(AttemptId.Create(Guid.NewGuid()), order, Now, new PublishedGrade(1, score, maxScore, Now));
}