using MonitoringService.Core;

namespace MonitoringService.Application;

internal sealed record EventDto(
    Guid AttemptId,
    Guid SessionId,
    Guid StudentId,
    Guid EventId,
    Guid PageInstanceId,
    long Sequence,
    DateTimeOffset OccurredAt,
    DateTimeOffset ReceivedAt,
    Guid? QuestionId,
    MonitoringSignal Signal
)
{
    public static EventDto From(RecordedSignal entry) => new(
        entry.Attempt.AttemptId.Value, entry.Attempt.SessionId.Value, entry.Attempt.StudentId.Value,
        entry.Event.EventId, entry.Event.PageInstanceId, entry.Event.Sequence,
        entry.Event.OccurredAt, entry.ReceivedAt, entry.Event.QuestionId, entry.Event.Signal);
}