namespace MonitoringService.Core;

public enum LogState
{
    Collecting,
    WaitingForBufferedEvents,
    Gathered
}