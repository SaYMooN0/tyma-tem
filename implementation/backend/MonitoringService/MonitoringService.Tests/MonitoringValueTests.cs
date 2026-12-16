using MonitoringService.Core;
using Shared.Domain.Errors;
using Shared.Domain.Serialization;

namespace MonitoringService.Tests;

public sealed class MonitoringValueTests
{
    [Test]
    public async Task FocusSignalPreservesObservedStateAndDuration() {
        var result = MonitoringSignal.ReadStored(new("FocusChanged", Focused: true, DurationMs: 1200));
        var signal = result is Ok<MonitoringSignal> valid
            ? valid.Value
            : throw new InvalidOperationException("Expected a valid focus signal.");

        var stored = AppJson.Read<SignalInput>(AppJson.Write(signal));
        await Assert.That(stored.Focused).IsTrue();
        await Assert.That(stored.DurationMs).IsEqualTo(1200L);
    }

    [Test]
    [Arguments("FocusChanged", null, 2)]
    [Arguments("FocusChanged", true, -1)]
    [Arguments("Unrecognized", false, 1)]
    public async Task SignalRejectsUnsupportedTypesAndMalformedPayloads(
        string type, bool? focused, long duration) {
        await Assert.That(MonitoringSignal.ReadStored(new(type, Focused: focused, DurationMs: duration)) is Err { Kind: ErrKind.Validation }).IsTrue();
    }

    [Test]
    public async Task PastedSignalsRejectTextThatCannotBeStoredInPostgresJson() {
        await Assert.That(MonitoringSignal.Parse(new("text_pasted", Region: "test", CharacterCount: 3, Text: "a\0b")) is Err { Kind: ErrKind.Validation }).IsTrue();
    }
}