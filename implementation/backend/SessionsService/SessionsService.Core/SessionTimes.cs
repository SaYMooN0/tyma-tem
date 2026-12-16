using Shared.Domain.Tests;

namespace SessionsService.Core;

public static class SessionTimes
{
    public static bool IsValid(SessionTime input) => input.Mode switch {
        SessionTimeMode.Manual => input.At is null,
        SessionTimeMode.Scheduled => input.At is not null,
        _ => false
    };

    public static bool OptionsLocked(SessionStatus status, bool manuallyStarted, DateTimeOffset? start,
        DateTimeOffset? end, DateTimeOffset now) =>
        status != SessionStatus.Open || manuallyStarted || start <= now || end <= now;

    public static bool IsChronological(SessionTime start, SessionTime end, DateTimeOffset now) =>
        (start.At is null || end.At is null || end.At > start.At) && (end.At is null || end.At > now);
}