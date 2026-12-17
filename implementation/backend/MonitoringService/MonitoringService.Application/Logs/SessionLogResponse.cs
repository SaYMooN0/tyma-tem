using MonitoringService.Core;

namespace MonitoringService.Application;

internal sealed record SessionLogResponse(
    IReadOnlyList<EventDto> Items,
    int? NextOffset,
    bool Delta
)
{
    public static SessionLogResponse From(SignalPage log) =>
        new(log.Items.Select(EventDto.From).ToArray(), log.NextOffset, log.Delta);
}