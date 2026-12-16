namespace MonitoringService.Application;

internal sealed record SignalAcknowledgement(IReadOnlyList<Guid> AcknowledgedEventIds);