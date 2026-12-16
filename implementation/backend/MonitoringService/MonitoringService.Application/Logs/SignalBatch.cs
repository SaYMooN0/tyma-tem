using System.Text.Json.Serialization;

namespace MonitoringService.Application;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record SignalBatch(EventInput?[]? Events);