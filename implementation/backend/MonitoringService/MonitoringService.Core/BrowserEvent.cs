using Shared.Domain.Errors;

namespace MonitoringService.Core;

public sealed record BrowserEvent
{
    private BrowserEvent(
        Guid eventId, Guid pageInstanceId, long sequence, DateTimeOffset occurredAt,
        Guid? questionId, MonitoringSignal signal) {
        EventId = eventId;
        PageInstanceId = pageInstanceId;
        Sequence = sequence;
        OccurredAt = occurredAt;
        QuestionId = questionId;
        Signal = signal;
    }

    public Guid EventId { get; }
    public Guid PageInstanceId { get; }
    public long Sequence { get; }
    public DateTimeOffset OccurredAt { get; }
    public Guid? QuestionId { get; }
    public MonitoringSignal Signal { get; }

    public static ErrOr<BrowserEvent> Parse(
        Guid eventId, Guid pageInstanceId, long sequence, DateTimeOffset occurredAt,
        Guid? questionId, MonitoringSignal signal) =>
        eventId == Guid.Empty || pageInstanceId == Guid.Empty || sequence <= 0
            || occurredAt == default || questionId == Guid.Empty
            ? new Err(ErrKind.Validation, "invalid_browser_event", "Проверьте идентификаторы, номер события и время.")
            : new Ok<BrowserEvent>(new(eventId, pageInstanceId, sequence, occurredAt.ToUniversalTime(), questionId, signal));
}