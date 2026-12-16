namespace MonitoringService.Core;

public sealed record RecordedSignal(
    AttemptScope Attempt,
    BrowserEvent Event,
    DateTimeOffset ReceivedAt
);