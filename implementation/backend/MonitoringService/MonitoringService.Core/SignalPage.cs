namespace MonitoringService.Core;

public sealed record SignalPage(
    IReadOnlyList<RecordedSignal> Items,
    int? NextOffset,
    bool Delta = false
);