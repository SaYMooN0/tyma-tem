using System.Text.Json.Serialization;
using System.Text.Json;

namespace MonitoringService.Application;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record EventInput(
    Guid EventId,
    Guid PageInstanceId,
    long Sequence,
    DateTimeOffset OccurredAt,
    Guid? QuestionId,
    JsonElement Signal
);