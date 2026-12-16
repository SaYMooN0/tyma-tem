namespace MonitoringService.Messaging;

internal sealed class MonitoringOptions
{
    public int BufferSeconds { get; set; } = 15;
}