using System.Text.Json.Serialization;

namespace MonitoringService.Core;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SignalInput(
    string? Type,
    bool? Visible = null,
    bool? Focused = null,
    long? DurationMs = null,
    string? Region = null,
    int? CharacterCount = null,
    string? Text = null,
    string? Shortcut = null,
    string? Method = null,
    string? Reason = null,
    string? NavigationType = null,
    string? VisibilityState = null
);