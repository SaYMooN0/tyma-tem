using System.Text.Json.Serialization;

namespace MonitoringService.Core;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PresenceSample(
    Guid PageInstanceId,
    long Sequence,
    [property: JsonRequired] bool Visible,
    [property: JsonRequired] bool Focused
);