using System.Text.Json.Serialization;
using Shared.Domain.Errors;

namespace MonitoringService.Core;

[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(PageHidden), "page_hidden")]
[JsonDerivedType(typeof(PageVisible), "page_visible")]
[JsonDerivedType(typeof(WindowBlurred), "window_blurred")]
[JsonDerivedType(typeof(WindowFocused), "window_focused")]
[JsonDerivedType(typeof(TextSelected), "text_selected")]
[JsonDerivedType(typeof(TextCopied), "text_copied")]
[JsonDerivedType(typeof(TextCut), "text_cut")]
[JsonDerivedType(typeof(TextPasted), "text_pasted")]
[JsonDerivedType(typeof(ContextMenuOpened), "context_menu_opened")]
[JsonDerivedType(typeof(PageReloaded), "page_reloaded")]
[JsonDerivedType(typeof(ScreenshotSuspected), "screenshot_suspected")]
[JsonDerivedType(typeof(DevToolsSuspected), "devtools_suspected")]
public abstract record MonitoringSignal
{
    private MonitoringSignal() { }

    private sealed record PageHidden : MonitoringSignal { public string VisibilityState => "hidden"; }
    private sealed record PageVisible(long DurationMs) : MonitoringSignal { public string VisibilityState => "visible"; }
    private sealed record WindowBlurred : MonitoringSignal { public bool Focused => false; }
    private sealed record WindowFocused(long DurationMs) : MonitoringSignal { public bool Focused => true; }
    private sealed record TextSelected(string Region, int CharacterCount) : MonitoringSignal;
    private sealed record TextCopied(string Region, int CharacterCount) : MonitoringSignal;
    private sealed record TextCut(string Region, int CharacterCount) : MonitoringSignal;
    private sealed record TextPasted(string Region, int CharacterCount, string Text) : MonitoringSignal;
    private sealed record ContextMenuOpened(string Region) : MonitoringSignal;
    private sealed record PageReloaded : MonitoringSignal { public string NavigationType => "reload"; }
    private sealed record ScreenshotSuspected(string Shortcut) : MonitoringSignal { public string Method => "shortcut"; }
    private sealed record DevToolsSuspected(string Method, string Reason) : MonitoringSignal;

    public static ErrOr<MonitoringSignal> Parse(SignalInput? input) {
        if (input?.Type is not { } type) return InvalidSignal;
        var region = input.Region is "test" or "other" ? input.Region : null;
        var count = input.CharacterCount;
        var duration = input.DurationMs;
        var empty = new SignalInput(type);
        MonitoringSignal? signal = type switch {
            "page_hidden" when input == (empty with { VisibilityState = "hidden" }) => new PageHidden(),
            "page_visible" when duration >= 0 && input == (empty with { VisibilityState = "visible", DurationMs = duration }) =>
                new PageVisible(duration.Value),
            "window_blurred" when input == (empty with { Focused = false }) => new WindowBlurred(),
            "window_focused" when duration >= 0 && input == (empty with { Focused = true, DurationMs = duration }) =>
                new WindowFocused(duration.Value),
            "page_reloaded" when input == (empty with { NavigationType = "reload" }) => new PageReloaded(),
            "text_selected" when region != null && count > 0 && input == (empty with { Region = region, CharacterCount = count }) =>
                new TextSelected(region, count.Value),
            "text_copied" when region != null && count >= 0 && input == (empty with { Region = region, CharacterCount = count }) =>
                new TextCopied(region, count.Value),
            "text_cut" when region != null && count >= 0 && input == (empty with { Region = region, CharacterCount = count }) =>
                new TextCut(region, count.Value),
            "context_menu_opened" when region != null && input == (empty with { Region = region }) =>
                new ContextMenuOpened(region),
            "text_pasted" when region != null && input.Text is { } text && !text.Contains('\0') &&
                input == (empty with { Region = region, Text = text, CharacterCount = text.Length }) =>
                new TextPasted(region, text.Length, text),
            "screenshot_suspected" when IsScreenshotShortcut(input.Shortcut) &&
                input == (empty with { Method = "shortcut", Shortcut = input.Shortcut }) =>
                new ScreenshotSuspected(input.Shortcut!),
            "devtools_suspected" when IsDevToolsShortcut(input.Reason) &&
                input == (empty with { Method = "shortcut", Reason = input.Reason }) =>
                new DevToolsSuspected("shortcut", input.Reason!),
            "devtools_suspected" when input.Reason is "width_gap" or "height_gap" &&
                input == (empty with { Method = "geometry", Reason = input.Reason }) =>
                new DevToolsSuspected("geometry", input.Reason),
            _ => null
        };
        return signal is null ? InvalidSignal : new Ok<MonitoringSignal>(signal);
    }

    public static ErrOr<MonitoringSignal> ReadStored(SignalInput input) {
        var region = input.Region switch { "Test" => "test", "Other" => "other", _ => input.Region };
        if (input is { Type: "SuspectedDevTools", Method: "Geometry" })
            return new Ok<MonitoringSignal>(new DevToolsSuspected("geometry", "unknown"));
        return Parse(input.Type switch {
            "FocusChanged" when input.Focused == true => new("window_focused", Focused: true, DurationMs: input.DurationMs ?? 0),
            "FocusChanged" when input.Focused == false => new("window_blurred", Focused: false),
            "VisibilityChanged" when input.Visible == true => new("page_visible", VisibilityState: "visible", DurationMs: input.DurationMs ?? 0),
            "VisibilityChanged" when input.Visible == false => new("page_hidden", VisibilityState: "hidden"),
            "TextPasted" => new("text_pasted", Region: region, Text: input.Text, CharacterCount: input.Text?.Length),
            "TextSelected" => new("text_selected", Region: region, CharacterCount: input.CharacterCount),
            "TextCopied" => new("text_copied", Region: region, CharacterCount: input.CharacterCount),
            "TextCut" => new("text_cut", Region: region, CharacterCount: input.CharacterCount),
            "ContextMenuOpened" => new("context_menu_opened", Region: region),
            "PageReloaded" => new("page_reloaded", NavigationType: "reload"),
            "SuspectedScreenshot" => new("screenshot_suspected", Method: "shortcut", Shortcut: input.Shortcut),
            "SuspectedDevTools" when input.Method == "Shortcut" => new("devtools_suspected", Method: "shortcut", Reason: input.Shortcut),
            _ => input
        });
    }

    private static Err InvalidSignal =>
        new(ErrKind.Validation, "invalid_monitoring_signal", "Проверьте тип сигнала и его поля.");

    private static bool IsScreenshotShortcut(string? shortcut) => shortcut is
        "PrintScreen" or "Win+PrintScreen" or "Alt+PrintScreen" or "Win+Shift+S"
        or "Cmd+Shift+3" or "Cmd+Shift+4" or "Cmd+Shift+5";

    private static bool IsDevToolsShortcut(string? shortcut) => shortcut is
        "F12" or "Ctrl+Shift+I" or "Ctrl+Shift+J" or "Ctrl+Shift+C"
        or "Cmd+Option+I" or "Cmd+Option+J" or "Cmd+Option+C";
}