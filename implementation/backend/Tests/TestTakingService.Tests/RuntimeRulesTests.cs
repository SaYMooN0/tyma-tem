using Shared.Domain.Errors;
using Shared.Domain.Ids;
using Shared.Domain.Serialization;
using Shared.Domain.Tests;
using Shared.Domain.Users;
using Shared.IntegrationEvents;
using TestTakingService.Core;

namespace Platform.Tests;

public sealed class RuntimeRulesTests
{
    [Test]
    public async Task DeficitOfNinetyFiveNeedsOneHundredAndOneVariantsInTwoBatches() =>
        await Assert.That(PoolRules.Plan(95).SequenceEqual(new[] { 100, 1 })).IsTrue();

    [Test]
    public async Task DeficitOfOneLeavesTwoExtraVariants() =>
        await Assert.That(PoolRules.Plan(1).SequenceEqual(new[] { 3 })).IsTrue();

    [Test]
    public async Task ScheduledCutoffDoesNotReleaseAfterSessionReferencesBeforeConfirmedClosure() {
        var policy = new CorrectAnswersVisibility(CorrectAnswersVisibilityMode.AfterSession);
        await Assert.That(RuntimeRules.ShowReference(policy, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, false, false)).IsFalse();
        await Assert.That(RuntimeRules.ShowReference(policy, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, true, false)).IsTrue();
    }

    [Test]
    public async Task ManagedSessionAcceptsOnlyAnOpenCurrentQuestion() {
        await Assert.That(RuntimeRules.CanAnswer(NavigationMode.SharedAndControlled, 0, 1, true, false)).IsFalse();
        await Assert.That(RuntimeRules.CanAnswer(NavigationMode.SharedAndControlled, 1, 1, false, false)).IsFalse();
        await Assert.That(RuntimeRules.CanAnswer(NavigationMode.SharedAndControlled, 1, 1, true, true)).IsFalse();
        await Assert.That(RuntimeRules.CanAnswer(NavigationMode.SharedAndControlled, 1, 1, true, false)).IsTrue();
    }
}