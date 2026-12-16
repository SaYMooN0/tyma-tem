using MonitoringService.Core;
using Shared.Domain.Errors;
using Shared.Domain.Serialization;

namespace MonitoringService.Database;

internal sealed record SignalRow(
    Guid AttemptId,
    Guid SessionId,
    Guid StudentId,
    Guid EventId,
    Guid PageInstanceId,
    long Sequence,
    DateTime OccurredAt,
    DateTime ReceivedAt,
    Guid? QuestionId,
    string Signal
)
{
    public RecordedSignal ToSignal() {
        var input = AppJson.Read<SignalInput>(Signal);
        if (MonitoringSignal.ReadStored(input) is not Ok<MonitoringSignal> signal) {
            throw new InvalidDataException("The stored browser signal is invalid.");
        }
        if (BrowserEvent.Parse(EventId, PageInstanceId, Sequence, OccurredAt, QuestionId, signal.Value) is not Ok<BrowserEvent> browserEvent) {
            throw new InvalidDataException("The stored monitoring event is invalid.");
        }

        return new RecordedSignal(AttemptRow.ReadScope(AttemptId, SessionId, StudentId), browserEvent.Value, ReceivedAt);
    }
}